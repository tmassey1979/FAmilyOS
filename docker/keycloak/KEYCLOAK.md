# Family OS — Keycloak

## Realm

- Realm id: `familyos`
- Import file: `docker/keycloak/realm-export.json` (mounted at first start)
- Theme: **familyos** (login) under `docker/keycloak/themes/familyos`

## Demo users (password: `password`)

| Username | Role intent |
|----------|-------------|
| `terry.owner` | Owner |
| `michelle.adult` | Adult |
| `mia.teen` | Teen |
| `eli.child` | Child |

These match API seed external ids.

## Brand theme

Custom login skin uses navy (`#0F172A`) and logos aligned with the mobile app.

Compose mounts `docker/keycloak/themes` → `/opt/keycloak/themes`.

Place `logo.png` under `themes/familyos/login/resources/img/` (copy from `mobile/assets/brand/play-icon-512.png`).

## Real login (not DevBypass)

Production compose sets `Auth__UseDevBypass` default **false**. Mobile supports native username/password sign-in through the public `familyos-mobile` client, with optional TOTP. Authorization Code + PKCE through the system browser remains available as a fallback:

```
https://auth.${DOMAIN}/realms/familyos
client_id=familyos-mobile

grant_type=password (native credential sign-in; no client secret is embedded in the app)
```

## Native account registration

The mobile app submits registration to the FamilyOS API. The API provisions users through a dedicated Keycloak service account; the mobile app never receives Keycloak admin credentials.

For production, set `KEYCLOAK_REGISTRATION_CLIENT_SECRET` to a long random secret in the Portainer stack environment. The Keycloak startup script applies it to the `familyos-registration` confidential service client and grants only the `realm-management/manage-users` role to its service account. The API receives the same secret through its private container environment. If it is unset, sign-in remains available but account registration fails closed with HTTP 503.

New accounts receive a Keycloak `VERIFY_EMAIL` action email and cannot sign in until the email address is verified. Keycloak enforces a 12-character minimum with uppercase, lowercase, and numeric characters, and realm brute-force protection remains enabled.

## Fingerprint MFA (WebAuthn)

Keycloak uses **WebAuthn** for platform biometrics (Touch ID, Android fingerprint, Windows Hello).

Realm enables:

1. **Webauthn Register** required action
2. WebAuthn policy with **platform** authenticator attachment

### Admin after first boot

1. `https://auth.${DOMAIN}` → Administration Console
2. Realm **familyos** → **Authentication** → **Required actions** → enable **Webauthn Register**
3. **Flows** → **browser** → add **WebAuthn Authenticator** as ALTERNATIVE under the forms subflow (password first, then fingerprint if enrolled)
4. **Realm settings** → **Themes** → Login = **familyos**

Users enroll: Account Console → Security key / Passkey → device fingerprint.

## Disable auto login

| Layer | Setting |
|-------|---------|
| API | `AUTH_USE_DEV_BYPASS=false` |
| Mobile | Sign in via Keycloak; unset `EXPO_PUBLIC_DEV_USER` |
