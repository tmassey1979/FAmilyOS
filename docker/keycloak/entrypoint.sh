#!/usr/bin/env bash
# Start Keycloak as PID 1 child, wait until HTTP is up, apply realm SMTP from env
# (Resend / SES), then wait on Keycloak so signals reach it.
# Secrets stay in runtime env (Portainer / compose) — never baked into the image.
set -euo pipefail

KC_HOME="${KC_HOME:-/opt/keycloak}"
KC_PORT="${KC_HTTP_PORT:-8080}"
REALM="${KEYCLOAK_REALM:-familyos}"
ADMIN_USER="${KC_BOOTSTRAP_ADMIN_USERNAME:-${KEYCLOAK_ADMIN:-admin}}"
ADMIN_PASS="${KC_BOOTSTRAP_ADMIN_PASSWORD:-${KEYCLOAK_ADMIN_PASSWORD:-}}"

SMTP_HOST="${KEYCLOAK_SMTP_HOST:-${EMAIL_SMTP_HOST:-smtp.resend.com}}"
SMTP_PORT="${KEYCLOAK_SMTP_PORT:-${EMAIL_SMTP_PORT:-587}}"
SMTP_USER="${KEYCLOAK_SMTP_USER:-${EMAIL_SMTP_USER:-resend}}"
SMTP_PASS="${KEYCLOAK_SMTP_PASSWORD:-${EMAIL_RESEND_API_KEY:-${EMAIL_SMTP_PASSWORD:-}}}"
SMTP_FROM="${KEYCLOAK_SMTP_FROM:-${EMAIL_FROM_ADDRESS:-noreply@familyos.app}}"
SMTP_FROM_NAME="${KEYCLOAK_SMTP_FROM_DISPLAY:-${EMAIL_FROM_NAME:-FamilyOS}}"
SMTP_STARTTLS="${KEYCLOAK_SMTP_STARTTLS:-true}"
SMTP_SSL="${KEYCLOAK_SMTP_SSL:-false}"
APPLY_SMTP="${KEYCLOAK_APPLY_SMTP:-true}"

wait_for_http() {
  local i
  for i in $(seq 1 90); do
    if (echo >"/dev/tcp/127.0.0.1/${KC_PORT}") >/dev/null 2>&1; then
      # Give management/admin a moment after the port opens
      sleep 5
      return 0
    fi
    sleep 2
  done
  return 1
}

apply_smtp() {
  if [ "$APPLY_SMTP" != "true" ] && [ "$APPLY_SMTP" != "1" ]; then
    echo "entrypoint: KEYCLOAK_APPLY_SMTP disabled — skipping SMTP config"
    return 0
  fi
  if [ -z "${SMTP_PASS}" ]; then
    echo "entrypoint: no SMTP password (set EMAIL_RESEND_API_KEY or KEYCLOAK_SMTP_PASSWORD) — skipping"
    return 0
  fi
  if [ -z "${ADMIN_PASS}" ]; then
    echo "entrypoint: no admin password — cannot run kcadm SMTP update"
    return 0
  fi

  echo "entrypoint: waiting for Keycloak on 127.0.0.1:${KC_PORT}..."
  if ! wait_for_http; then
    echo "entrypoint: Keycloak did not open port ${KC_PORT} in time — SMTP not applied"
    return 0
  fi

  echo "entrypoint: configuring SMTP for realm ${REALM} (host=${SMTP_HOST})..."
  if ! "${KC_HOME}/bin/kcadm.sh" config credentials \
      --server "http://127.0.0.1:${KC_PORT}" \
      --realm master \
      --user "${ADMIN_USER}" \
      --password "${ADMIN_PASS}"; then
    echo "entrypoint: kcadm login failed — SMTP not applied"
    return 0
  fi

  if "${KC_HOME}/bin/kcadm.sh" update "realms/${REALM}" \
      -s "smtpServer.host=${SMTP_HOST}" \
      -s "smtpServer.port=${SMTP_PORT}" \
      -s "smtpServer.from=${SMTP_FROM}" \
      -s "smtpServer.fromDisplayName=${SMTP_FROM_NAME}" \
      -s "smtpServer.user=${SMTP_USER}" \
      -s "smtpServer.password=${SMTP_PASS}" \
      -s "smtpServer.auth=true" \
      -s "smtpServer.starttls=${SMTP_STARTTLS}" \
      -s "smtpServer.ssl=${SMTP_SSL}"; then
    echo "entrypoint: SMTP applied for realm ${REALM} from=${SMTP_FROM}"
  else
    echo "entrypoint: kcadm SMTP update failed (realm may still be importing — check logs)"
  fi
}

if [ "$#" -eq 0 ]; then
  set -- start --import-realm --hostname-strict=false
fi

# Run Keycloak in the background so we can apply SMTP after it is up,
# then wait on it (keeps signals and exit codes correct).
"${KC_HOME}/bin/kc.sh" "$@" &
KC_PID=$!

# If Keycloak exits early, surface that
trap 'kill -TERM $KC_PID 2>/dev/null; wait $KC_PID; exit $?' TERM INT

apply_smtp

wait "$KC_PID"
exit $?
