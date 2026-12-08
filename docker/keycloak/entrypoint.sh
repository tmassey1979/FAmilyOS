#!/usr/bin/env bash
# Start Keycloak as PID 1 child, wait until HTTP/admin are ready, apply and verify
# realm SMTP from runtime environment (Resend / SES), then wait on Keycloak.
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
SMTP_ATTEMPTS="${KEYCLOAK_SMTP_ATTEMPTS:-12}"
SMTP_RETRY_SECONDS="${KEYCLOAK_SMTP_RETRY_SECONDS:-5}"

wait_for_http() {
  local i
  for i in $(seq 1 90); do
    if (echo >"/dev/tcp/127.0.0.1/${KC_PORT}") >/dev/null 2>&1; then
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
  if [ -z "$SMTP_PASS" ]; then
    echo "entrypoint: WARNING: SMTP credentials are missing; Keycloak email actions will not work until configured"
    return 1
  fi
  if [ -z "$ADMIN_PASS" ]; then
    echo "entrypoint: WARNING: Keycloak admin password is missing; cannot configure realm SMTP"
    return 1
  fi

  echo "entrypoint: waiting for Keycloak on 127.0.0.1:${KC_PORT}..."
  if ! wait_for_http; then
    echo "entrypoint: ERROR: Keycloak did not open port ${KC_PORT} in time; SMTP not applied"
    return 1
  fi

  local attempt
  for attempt in $(seq 1 "$SMTP_ATTEMPTS"); do
    echo "entrypoint: applying SMTP to realm ${REALM} (attempt ${attempt}/${SMTP_ATTEMPTS}, host=${SMTP_HOST})..."
    if "${KC_HOME}/bin/kcadm.sh" config credentials \
        --server "http://127.0.0.1:${KC_PORT}" \
        --realm master \
        --user "$ADMIN_USER" \
        --password "$ADMIN_PASS" >/dev/null 2>&1; then
      if "${KC_HOME}/bin/kcadm.sh" update "realms/${REALM}" \
          -s "smtpServer.host=${SMTP_HOST}" \
          -s "smtpServer.port=${SMTP_PORT}" \
          -s "smtpServer.from=${SMTP_FROM}" \
          -s "smtpServer.fromDisplayName=${SMTP_FROM_NAME}" \
          -s "smtpServer.user=${SMTP_USER}" \
          -s "smtpServer.password=${SMTP_PASS}" \
          -s "smtpServer.auth=true" \
          -s "smtpServer.starttls=${SMTP_STARTTLS}" \
          -s "smtpServer.ssl=${SMTP_SSL}" >/dev/null 2>&1; then
        # Read back only non-secret SMTP fields. Never print or compare the password.
        local realm_config
        if realm_config=$("${KC_HOME}/bin/kcadm.sh" get "realms/${REALM}" 2>/dev/null) \
          && printf '%s' "$realm_config" | grep -Fq '"host"' \
          && printf '%s' "$realm_config" | grep -Fq "$SMTP_HOST" \
          && printf '%s' "$realm_config" | grep -Fq '"from"' \
          && printf '%s' "$realm_config" | grep -Fq "$SMTP_FROM" \
          && printf '%s' "$realm_config" | grep -Fq '"user"' \
          && printf '%s' "$realm_config" | grep -Fq "$SMTP_USER"; then
          echo "entrypoint: SMTP configuration verified for realm ${REALM} (host=${SMTP_HOST}, from=${SMTP_FROM})"
          return 0
        fi
        echo "entrypoint: SMTP update returned success but read-back verification did not match"
      else
        echo "entrypoint: Keycloak SMTP update failed; will retry"
      fi
    else
      echo "entrypoint: Keycloak admin API is not ready; will retry"
    fi

    if [ "$attempt" -lt "$SMTP_ATTEMPTS" ]; then
      sleep "$SMTP_RETRY_SECONDS"
    fi
  done

  echo "entrypoint: ERROR: SMTP configuration could not be applied and verified after ${SMTP_ATTEMPTS} attempts"
  return 1
}

apply_auth_security_defaults() {
  echo "entrypoint: waiting to apply optional MFA policy and native credential grant policy..."
  if ! wait_for_http; then
    echo "entrypoint: ERROR: Keycloak is not reachable; auth security defaults were not applied"
    return 1
  fi

  local attempt clients client_id
  for attempt in $(seq 1 "$SMTP_ATTEMPTS"); do
    if "${KC_HOME}/bin/kcadm.sh" config credentials \
        --server "http://127.0.0.1:${KC_PORT}" \
        --realm master \
        --user "$ADMIN_USER" \
        --password "$ADMIN_PASS" >/dev/null 2>&1 \
      && "${KC_HOME}/bin/kcadm.sh" update "realms/${REALM}" \
        -s "otpPolicyType=totp" \
        -s "otpPolicyAlgorithm=HmacSHA1" \
        -s "otpPolicyDigits=6" \
        -s "otpPolicyPeriod=30" \
        -s "otpPolicyLookAheadWindow=1" \
        -s "otpPolicyCodeReusable=false" \
        -s "verifyEmail=true" \
        -s "passwordPolicy=length(12) and upperCase(1) and lowerCase(1) and digits(1)" >/dev/null 2>&1 \
      && clients=$("${KC_HOME}/bin/kcadm.sh" get clients -r "$REALM" -q "clientId=familyos-mobile" 2>/dev/null); then
      client_id=$(printf '%s' "$clients" | sed -nE 's/.*"id"[[:space:]]*:[[:space:]]*"([^"]+)".*/\1/p' | head -n 1)
      if [ -n "$client_id" ] \
        && "${KC_HOME}/bin/kcadm.sh" update "clients/${client_id}" -r "$REALM" \
          -s "directAccessGrantsEnabled=true" >/dev/null 2>&1; then
        echo "entrypoint: optional TOTP policy applied; native username/password grant enabled for FamilyOS mobile client"
        return 0
      fi
    fi

    echo "entrypoint: realm/client security defaults are not ready (attempt ${attempt}/${SMTP_ATTEMPTS}); will retry"
    if [ "$attempt" -lt "$SMTP_ATTEMPTS" ]; then
      sleep "$SMTP_RETRY_SECONDS"
    fi
  done

  echo "entrypoint: ERROR: unable to apply optional TOTP policy and enable native credential grant after ${SMTP_ATTEMPTS} attempts"
  return 1
}

apply_registration_service_account() {
  local registration_secret="${KEYCLOAK_REGISTRATION_CLIENT_SECRET:-}"
  if [ -z "$registration_secret" ]; then
    echo "entrypoint: KEYCLOAK_REGISTRATION_CLIENT_SECRET is unset; native account registration remains disabled"
    return 0
  fi

  local attempt clients registration_client_id management_clients management_client_id
  for attempt in $(seq 1 "$SMTP_ATTEMPTS"); do
    if clients=$("${KC_HOME}/bin/kcadm.sh" get clients -r "$REALM" -q "clientId=familyos-registration" 2>/dev/null); then
      registration_client_id=$(printf '%s' "$clients" | sed -nE 's/.*"id"[[:space:]]*:[[:space:]]*"([^"]+)".*/\1/p' | head -n 1)
      if [ -n "$registration_client_id" ] \
        && "${KC_HOME}/bin/kcadm.sh" update "clients/${registration_client_id}" -r "$REALM" \
          -s "secret=$registration_secret" \
          -s "serviceAccountsEnabled=true" \
          -s "enabled=true" >/dev/null 2>&1 \
        && management_clients=$("${KC_HOME}/bin/kcadm.sh" get clients -r "$REALM" -q "clientId=realm-management" 2>/dev/null); then
        management_client_id=$(printf '%s' "$management_clients" | sed -nE 's/.*"id"[[:space:]]*:[[:space:]]*"([^"]+)".*/\1/p' | head -n 1)
        if [ -n "$management_client_id" ] \
          && "${KC_HOME}/bin/kcadm.sh" add-roles -r "$REALM" \
            --uusername "service-account-familyos-registration" \
            --cclientid "$management_client_id" \
            --rolename "manage-users" >/dev/null 2>&1; then
          echo "entrypoint: least-privilege manage-users role assigned to FamilyOS registration service account"
          return 0
        fi
      fi
    fi

    echo "entrypoint: registration service account setup is not ready (attempt ${attempt}/${SMTP_ATTEMPTS}); will retry"
    if [ "$attempt" -lt "$SMTP_ATTEMPTS" ]; then
      sleep "$SMTP_RETRY_SECONDS"
    fi
  done

  echo "entrypoint: ERROR: unable to configure FamilyOS registration service account"
  return 1
}

if [ "$#" -eq 0 ]; then
  set -- start --import-realm --hostname-strict=false
fi

"${KC_HOME}/bin/kc.sh" "$@" &
KC_PID=$!

cleanup() {
  kill -TERM "$KC_PID" 2>/dev/null || true
  wait "$KC_PID" || true
}
trap cleanup TERM INT

if ! apply_smtp; then
  echo "entrypoint: WARNING: Keycloak is staying online, but email verification and password recovery may be unavailable"
fi

if ! apply_auth_security_defaults; then
  echo "entrypoint: FATAL: refusing to run Keycloak with unverified FamilyOS authentication security defaults"
  kill -TERM "$KC_PID" 2>/dev/null || true
  wait "$KC_PID" || true
  exit 1
fi

if ! apply_registration_service_account; then
  echo "entrypoint: WARNING: native account registration is unavailable until the registration service account is configured"
fi

wait "$KC_PID"
exit $?
