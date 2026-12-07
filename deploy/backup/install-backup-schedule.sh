#!/usr/bin/env bash
set -Eeuo pipefail

fail() { printf '[familyos-backup-install] ERROR: %s\n' "$*" >&2; exit 1; }
ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
ENV_FILE="$ROOT_DIR/deploy/familyos/.env"
KEY_FILE="/etc/familyos/backup.agekey"
SERVICE_FILE="/etc/systemd/system/familyos-backup.service"
TIMER_FILE="/etc/systemd/system/familyos-backup.timer"

[[ "$(id -u)" -eq 0 ]] || fail "Run with sudo."
[[ -f "$ENV_FILE" ]] || fail "Missing $ENV_FILE. Configure the production stack environment first."
for tool in docker age aws systemctl; do
  command -v "$tool" >/dev/null 2>&1 || fail "Required tool '$tool' is not installed."
done
[[ -r "$KEY_FILE" ]] || fail "Create the age identity at $KEY_FILE before enabling backups."
key_mode="$(stat -c '%a' "$KEY_FILE")"
[[ "$key_mode" == "600" || "$key_mode" == "400" ]] || fail "$KEY_FILE must have mode 600 or 400."

# Read only the required KEY=value entries. Never source the deployment .env file:
# it contains production secrets and is configuration data, not trusted shell code.
read_env_value() {
  local name="$1" line value
  line="$(grep -m1 -E "^[[:space:]]*${name}=" "$ENV_FILE" || true)"
  [[ -n "$line" ]] || return 1
  value="${line#*=}"
  value="${value%command -v pg_isready >/dev/null 2>&1 || true
aws sts get-caller-identity >/dev/null || fail "AWS identity is unavailable; attach an EC2 instance role."
docker inspect "$BACKUP_POSTGRES_CONTAINER" >/dev/null 2>&1 || fail "PostgreSQL container '$BACKUP_POSTGRES_CONTAINER' was not found."

cat > "$SERVICE_FILE" <<EOF
[Unit]
Description=Encrypted FamilyOS PostgreSQL backup to S3
Wants=network-online.target
After=network-online.target docker.service
Requires=docker.service

[Service]
Type=oneshot
EnvironmentFile=$ENV_FILE
Environment=BACKUP_AGE_IDENTITY_FILE=$KEY_FILE
WorkingDirectory=$ROOT_DIR
ExecStart=/bin/bash $ROOT_DIR/deploy/backup/backup-postgres.sh
User=root
NoNewPrivileges=true
PrivateTmp=true
ProtectHome=true
ProtectSystem=full
EOF

cat > "$TIMER_FILE" <<'EOF'
[Unit]
Description=Daily encrypted FamilyOS PostgreSQL backup

[Timer]
OnCalendar=*-*-* 02:15:00 UTC
RandomizedDelaySec=15m
Persistent=true
Unit=familyos-backup.service

[Install]
WantedBy=timers.target
EOF

chmod 0644 "$SERVICE_FILE" "$TIMER_FILE"
systemctl daemon-reload
systemctl start familyos-backup.service
systemctl enable --now familyos-backup.timer
printf '[familyos-backup-install] Daily backup timer enabled.\n'
systemctl status familyos-backup.timer --no-pager
\\r'}"
  case "$value" in
    \"*\") value="${value:1:${#value}-2}" ;;
    \'*\') value="${value:1:${#value}-2}" ;;
  esac
  printf -v "$name" '%s' "$value"
  export "$name"
}

for name in POSTGRES_USER POSTGRES_DB BACKUP_POSTGRES_CONTAINER BACKUP_S3_BUCKET BACKUP_AGE_RECIPIENT AWS_REGION; do
  read_env_value "$name" || fail "$name must be configured in $ENV_FILE."
  [[ -n "${!name:-}" ]] || fail "$name must be configured in $ENV_FILE."
done
command -v pg_isready >/dev/null 2>&1 || true
aws sts get-caller-identity >/dev/null || fail "AWS identity is unavailable; attach an EC2 instance role."
docker inspect "$BACKUP_POSTGRES_CONTAINER" >/dev/null 2>&1 || fail "PostgreSQL container '$BACKUP_POSTGRES_CONTAINER' was not found."

cat > "$SERVICE_FILE" <<EOF
[Unit]
Description=Encrypted FamilyOS PostgreSQL backup to S3
Wants=network-online.target
After=network-online.target docker.service
Requires=docker.service

[Service]
Type=oneshot
EnvironmentFile=$ENV_FILE
Environment=BACKUP_AGE_IDENTITY_FILE=$KEY_FILE
WorkingDirectory=$ROOT_DIR
ExecStart=/bin/bash $ROOT_DIR/deploy/backup/backup-postgres.sh
User=root
NoNewPrivileges=true
PrivateTmp=true
ProtectHome=true
ProtectSystem=full
EOF

cat > "$TIMER_FILE" <<'EOF'
[Unit]
Description=Daily encrypted FamilyOS PostgreSQL backup

[Timer]
OnCalendar=*-*-* 02:15:00 UTC
RandomizedDelaySec=15m
Persistent=true
Unit=familyos-backup.service

[Install]
WantedBy=timers.target
EOF

chmod 0644 "$SERVICE_FILE" "$TIMER_FILE"
systemctl daemon-reload
systemctl start familyos-backup.service
systemctl enable --now familyos-backup.timer
printf '[familyos-backup-install] Daily backup timer enabled.\n'
systemctl status familyos-backup.timer --no-pager
