#!/usr/bin/env bash
set -Eeuo pipefail

log() { printf '[familyos-backup] %s\n' "$*"; }
fail() { log "ERROR: $*"; exit 1; }
require() { [[ -n "${!1:-}" ]] || fail "Required setting $1 is missing."; }

require POSTGRES_USER
require POSTGRES_DB
require BACKUP_POSTGRES_CONTAINER
require BACKUP_S3_BUCKET
require BACKUP_AGE_RECIPIENT
require AWS_REGION

BACKUP_DATABASES="${BACKUP_DATABASES:-${POSTGRES_DB},keycloak}"
IFS=',' read -r -a databases <<< "$BACKUP_DATABASES"
(("${#databases[@]}" > 0)) || fail "BACKUP_DATABASES contains no databases."

command -v docker >/dev/null 2>&1 || fail "docker is not installed."
command -v age >/dev/null 2>&1 || fail "age is not installed."
command -v aws >/dev/null 2>&1 || fail "AWS CLI is not installed."

docker inspect "$BACKUP_POSTGRES_CONTAINER" >/dev/null 2>&1 \
  || fail "PostgreSQL container '$BACKUP_POSTGRES_CONTAINER' was not found."
aws sts get-caller-identity >/dev/null \
  || fail "AWS credentials are unavailable. Attach a least-privilege EC2 instance role."

timestamp="$(date -u +%Y%m%dT%H%M%SZ)"
is_month_start="$(date -u +%d)"
for database in "${databases[@]}"; do
  database="$(printf '%s' "$database" | tr -d '[:space:]')"
  [[ "$database" =~ ^[A-Za-z0-9_]+$ ]] || fail "Invalid database name in BACKUP_DATABASES."
  docker exec -u postgres "$BACKUP_POSTGRES_CONTAINER" \
    pg_isready -U "$POSTGRES_USER" -d "$database" >/dev/null \
    || fail "PostgreSQL database '$database' is not ready."

  staging_key="familyos/staging/${database}/${timestamp}.dump.age"
  staging_uri="s3://${BACKUP_S3_BUCKET}/${staging_key}"
  daily_key="familyos/daily/${database}/${timestamp}.dump.age"
  daily_uri="s3://${BACKUP_S3_BUCKET}/${daily_key}"
  log "Creating encrypted PostgreSQL backup for database '$database'."

  # Stream directly from pg_dump through age to S3: no plaintext dump is written to disk.
  # Upload under staging first so a failed/partial stream is never selected as the latest backup.
  docker exec -u postgres "$BACKUP_POSTGRES_CONTAINER" \
    pg_dump --format=custom --no-owner --no-acl -U "$POSTGRES_USER" -d "$database" \
    | age --recipient "$BACKUP_AGE_RECIPIENT" \
    | aws s3 cp - "$staging_uri" --region "$AWS_REGION" --sse AES256 --only-show-errors

  staging_size="$(aws s3api head-object --bucket "$BACKUP_S3_BUCKET" --key "$staging_key" \
    --region "$AWS_REGION" --query ContentLength --output text)"
  [[ "$staging_size" =~ ^[0-9]+$ ]] && (( staging_size > 0 )) \
    || fail "Staged backup for '$database' failed S3 object-size verification."

  aws s3 cp "$staging_uri" "$daily_uri" --region "$AWS_REGION" --sse AES256 --only-show-errors
  daily_size="$(aws s3api head-object --bucket "$BACKUP_S3_BUCKET" --key "$daily_key" \
    --region "$AWS_REGION" --query ContentLength --output text)"
  [[ "$daily_size" =~ ^[0-9]+$ ]] && (( daily_size > 0 )) \
    || fail "Published backup for '$database' failed S3 object-size verification."
  log "Verified daily backup for '$database': $daily_uri ($daily_size encrypted bytes)."

  if [[ "$is_month_start" == "01" ]]; then
    monthly_key="familyos/monthly/${database}/${timestamp}.dump.age"
    monthly_uri="s3://${BACKUP_S3_BUCKET}/${monthly_key}"
    aws s3 cp "$daily_uri" "$monthly_uri" --region "$AWS_REGION" --sse AES256 --only-show-errors
    monthly_size="$(aws s3api head-object --bucket "$BACKUP_S3_BUCKET" --key "$monthly_key" \
      --region "$AWS_REGION" --query ContentLength --output text)"
    [[ "$monthly_size" =~ ^[0-9]+$ ]] && (( monthly_size > 0 )) \
      || fail "Monthly archive for '$database' failed S3 object-size verification."
    log "Verified monthly archive for '$database': $monthly_uri ($monthly_size encrypted bytes)."
  fi
done

log "All configured database backups completed successfully."
