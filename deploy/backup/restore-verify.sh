#!/usr/bin/env bash
set -Eeuo pipefail

log() { printf '[familyos-restore-verify] %s\n' "$*"; }
fail() { log "ERROR: $*"; exit 1; }
require() { [[ -n "${!1:-}" ]] || fail "Required setting $1 is missing."; }

require BACKUP_S3_BUCKET
require AWS_REGION
require BACKUP_AGE_IDENTITY_FILE
[[ -r "$BACKUP_AGE_IDENTITY_FILE" ]] || fail "Age private identity is not readable."
command -v docker >/dev/null 2>&1 || fail "docker is not installed."
command -v age >/dev/null 2>&1 || fail "age is not installed."
command -v aws >/dev/null 2>&1 || fail "AWS CLI is not installed."

backup_uri="${1:-}"
if [[ -z "$backup_uri" ]]; then
  latest_key="$(aws s3 ls "s3://${BACKUP_S3_BUCKET}/familyos/daily/" --region "$AWS_REGION" \
    | awk '{print $4}' | sort | tail -n 1)"
  [[ -n "$latest_key" ]] || fail "No daily backups were found in S3."
  backup_uri="s3://${BACKUP_S3_BUCKET}/familyos/daily/${latest_key}"
fi

expected_prefix="s3://${BACKUP_S3_BUCKET}/familyos/"
[[ "$backup_uri" == "$expected_prefix"* ]] || fail "Backup URI must be inside the configured FamilyOS backup bucket/prefix."
aws s3api head-object --bucket "$BACKUP_S3_BUCKET" --key "${backup_uri#s3://${BACKUP_S3_BUCKET}/}" \
  --region "$AWS_REGION" >/dev/null

suffix="$(date -u +%Y%m%d%H%M%S)-$$"
container="familyos-restore-verify-${suffix}"
temporary_password="$(openssl rand -hex 24)"
start_time="$(date +%s)"
cleanup() { docker rm -f "$container" >/dev/null 2>&1 || true; }
trap cleanup EXIT

log "Starting an isolated temporary PostgreSQL container for restore verification."
docker run --detach --rm --name "$container" --network none \
  --env POSTGRES_PASSWORD="$temporary_password" \
  --env POSTGRES_DB=restore_verify postgres:16-alpine >/dev/null

ready=0
for _ in $(seq 1 60); do
  if docker exec "$container" pg_isready -U postgres -d restore_verify >/dev/null 2>&1; then
    ready=1
    break
  fi
  sleep 1
done
(( ready == 1 )) || fail "Temporary PostgreSQL did not become ready."

log "Decrypting the selected backup and restoring into the isolated database."
aws s3 cp "$backup_uri" - --region "$AWS_REGION" --only-show-errors \
  | age --decrypt --identity "$BACKUP_AGE_IDENTITY_FILE" \
  | docker exec --interactive --user postgres "$container" \
      pg_restore --exit-on-error --no-owner --no-acl -U postgres -d restore_verify

table_count="$(docker exec "$container" psql -U postgres -d restore_verify -Atqc \
  "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = 'familyos';")"
[[ "$table_count" =~ ^[0-9]+$ ]] && (( table_count > 0 )) \
  || fail "Restore completed but no FamilyOS schema tables were found."

elapsed="$(( $(date +%s) - start_time ))"
log "RESTORE VERIFIED: $table_count FamilyOS tables restored in ${elapsed}s from $backup_uri."
log "Temporary database will be removed automatically."
