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

command -v docker >/dev/null 2>&1 || fail "docker is not installed."
command -v age >/dev/null 2>&1 || fail "age is not installed."
command -v aws >/dev/null 2>&1 || fail "AWS CLI is not installed."

docker inspect "$BACKUP_POSTGRES_CONTAINER" >/dev/null 2>&1   || fail "PostgreSQL container '$BACKUP_POSTGRES_CONTAINER' was not found."
docker exec -u postgres "$BACKUP_POSTGRES_CONTAINER" \
  pg_isready -U "$POSTGRES_USER" -d "$POSTGRES_DB" >/dev/null \
  || fail "PostgreSQL is not ready."

aws sts get-caller-identity >/dev/null \
  || fail "AWS credentials are unavailable. Attach a least-privilege EC2 instance role."

timestamp="$(date -u +%Y%m%dT%H%M%SZ)"
daily_key="familyos/daily/${timestamp}.dump.age"
daily_uri="s3://${BACKUP_S3_BUCKET}/${daily_key}"

log "Creating encrypted PostgreSQL backup for database '$POSTGRES_DB'."
# Stream directly from pg_dump through age to S3: no plaintext dump is written to disk.
docker exec -u postgres "$BACKUP_POSTGRES_CONTAINER" \
  pg_dump --format=custom --no-owner --no-acl -U "$POSTGRES_USER" -d "$POSTGRES_DB" \
  | age --recipient "$BACKUP_AGE_RECIPIENT" \
  | aws s3 cp - "$daily_uri" --region "$AWS_REGION" --sse AES256 --only-show-errors

daily_size="$(aws s3api head-object --bucket "$BACKUP_S3_BUCKET" --key "$daily_key" \
  --region "$AWS_REGION" --query ContentLength --output text)"
[[ "$daily_size" =~ ^[0-9]+$ ]] && (( daily_size > 0 )) \
  || fail "Uploaded backup failed the S3 object-size verification."

log "Verified daily backup: $daily_uri ($daily_size bytes encrypted)."

if [[ "$(date -u +%d)" == "01" ]]; then
  monthly_key="familyos/monthly/${timestamp}.dump.age"
  monthly_uri="s3://${BACKUP_S3_BUCKET}/${monthly_key}"
  aws s3 cp "$daily_uri" "$monthly_uri" --region "$AWS_REGION" --sse AES256 --only-show-errors
  monthly_size="$(aws s3api head-object --bucket "$BACKUP_S3_BUCKET" --key "$monthly_key" \
    --region "$AWS_REGION" --query ContentLength --output text)"
  [[ "$monthly_size" =~ ^[0-9]+$ ]] && (( monthly_size > 0 )) \
    || fail "Monthly archive failed the S3 object-size verification."
  log "Verified monthly archive: $monthly_uri ($monthly_size bytes encrypted)."
fi

log "Backup completed successfully."
