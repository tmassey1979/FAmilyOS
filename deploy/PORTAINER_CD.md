# Portainer continuous deploy (AWS)

Backend runs on EC2 behind Traefik; Portainer manages the **familyos** Git stack.

## Live endpoints

| Service | URL |
|---------|-----|
| API health | https://api.18.226.226.118.sslip.io/health |
| Keycloak | https://auth.18.226.226.118.sslip.io |
| Grafana (observability profile) | https://grafana.18.226.226.118.sslip.io |
| Portainer | https://portainer.18.226.226.118.sslip.io |

## Free HTTPS certificates (Let's Encrypt)

- Traefik obtains and renews trusted TLS certificates automatically using the free Let's Encrypt ACME HTTP-01 challenge.
- `deploy/traefik/docker-compose.yml` passes the ACME email, persistent certificate store (`traefik_letsencrypt`), and HTTP challenge entrypoint to Traefik.
- Set `ACME_EMAIL` in `deploy/traefik/.env` before starting or updating the edge stack. Use an email address you can access for expiry/security notices.
- Keep inbound TCP ports **80 and 443** open in the AWS security group and host firewall. Port 80 is required for HTTP-01 validation; Traefik redirects ordinary HTTP traffic to HTTPS after the challenge is handled.
- The existing `*.18.226.226.118.sslip.io` service hostnames can be used without buying a domain, provided public DNS resolves to this EC2 host and Let's Encrypt can reach port 80.
- Never delete the `traefik_letsencrypt` volume; it stores ACME account and certificate state.

Create the local environment file:

```bash
cp deploy/traefik/.env.example deploy/traefik/.env
# Edit ACME_EMAIL, DOMAIN, and any other required values
```

Then redeploy the edge stack from the directory containing the compose file so its relative mounts resolve correctly:

```bash
docker compose --env-file deploy/traefik/.env -f deploy/traefik/docker-compose.yml up -d
```

## Optional observability stack

To deploy Prometheus, Loki, Alloy, and Grafana, add `GRAFANA_ADMIN_USER` and
a strong `GRAFANA_ADMIN_PASSWORD` under the Portainer stack environment
variables, then enable the `observability` Compose profile. Portainer Git
stacks do not automatically read `deploy/familyos/.env`. The Compose
placeholder is only there to prevent a missing variable from blocking the
core stack; replace it before exposing Grafana.

The static Traefik file includes the Grafana host route to
`familyos-grafana-1:3000`. Create the `grafana` DNS record to the same
server IP. Do not expose Loki, Prometheus, or Alloy ports publicly.

## Stack identity

| Field | Value |
|-------|-------|
| Stack name | `familyos` |
| Stack id | `2` |
| Endpoint id | `2` (`local`) |
| Compose path | `deploy/familyos/docker-compose.yml` |
| Git branch | `main` |

## GitHub secrets

| Secret | Required | Notes |
|--------|----------|-------|
| `PORTAINER_WEBHOOK_URL` | **Preferred** | Full webhook URL from Portainer |
| `PORTAINER_URL` | Fallback | `https://portainer.18.226.226.118.sslip.io` |
| `PORTAINER_API_KEY` | Fallback | Portainer access token |
| `PORTAINER_STACK_ID` | Fallback | `2` |
| `PORTAINER_ENDPOINT_ID` | Fallback | `2` |

## Enable webhook (recommended, one-time)

1. Open Portainer → **Stacks** → **familyos**
2. **Editor** (or Git details) → **Automatic updates / GitOps**
3. Enable **Webhook**
4. Copy the webhook URL
5. GitHub → Settings → Secrets → Actions → `PORTAINER_WEBHOOK_URL` = that URL

## API forwarded-header trust

`FORWARDED_HEADERS_KNOWN_NETWORKS` is optional so a fresh Portainer GitOps deployment can load
its Compose file without an undocumented environment variable. When it is blank, the API keeps
ASP.NET Core's loopback-only trusted proxy defaults; forwarded headers from Traefik are therefore
ignored until the real proxy subnet is configured. This is intentionally fail-closed rather than
trusting an assumed or overly broad private network.

On the Docker host, identify the actual subnet of the external `proxy` network:

```bash
docker network inspect proxy --format '{{range .IPAM.Config}}{{.Subnet}}{{end}}'
```

Set `FORWARDED_HEADERS_KNOWN_NETWORKS` to that exact CIDR in Portainer → Stacks → familyos →
Environment variables, then trigger the GitOps update. Do not use `0.0.0.0/0` or guess the subnet.

## Transactional and Keycloak email credentials

FamilyOS has two separate email senders: the API sends family invitations through
`IEmailSender`, while Keycloak sends account-verification and password-recovery
messages through realm SMTP. Configure both paths in Portainer.

For Resend:
- `EMAIL_PROVIDER=Resend`
- `EMAIL_RESEND_API_KEY=re_...`
- `KEYCLOAK_SMTP_HOST=smtp.resend.com`
- `KEYCLOAK_SMTP_PORT=587`
- `KEYCLOAK_SMTP_USER=resend`
- `KEYCLOAK_SMTP_PASSWORD=re_...` (the same Resend API key). **Required:** the
  Keycloak entrypoint no longer falls back to `EMAIL_RESEND_API_KEY`, so leaving this
  blank skips realm SMTP and account-verification email silently fails.

For Amazon SES:
- `EMAIL_PROVIDER=Ses`
- `EMAIL_SES_SMTP_USERNAME` and `EMAIL_SES_SMTP_PASSWORD` for API invitations
- `KEYCLOAK_SMTP_HOST=email-smtp.us-east-1.amazonaws.com`
- `KEYCLOAK_SMTP_PORT=587`
- `KEYCLOAK_SMTP_USER` = the SES SMTP username
- `KEYCLOAK_SMTP_PASSWORD` = the SES SMTP password (not the AWS secret access key)

Use a sender address/domain verified by the selected provider and complete its required
DNS authentication (SPF/DKIM). Do not assume that a successful API build means mail is
configured. After changing Portainer variables, redeploy the stack and inspect the
Keycloak startup log for the secret-safe message confirming SMTP configuration was
applied and read back. Then verify a new account email and a FamilyOS invitation against
real inboxes, including spam/suppression behavior. Never paste provider secrets into
GitHub, source files or chat.

### Verifying delivery after a deploy

1. `GET /health/ready` and check the `email-configuration` entry. `Degraded` names the
   missing piece (for example "Resend API credentials are missing" or "SES SMTP
   connection settings are incomplete") without echoing any secret.
2. API path: as the household **owner**, call `POST /api/email-diagnostics/test`
   (limited to 3 per hour). It sends one fixed test message to the owner's own account
   address and returns `{ provider, accepted, outcome }`, where `outcome` is one of
   `accepted`, `not_configured`, `provider_unauthorized` (bad key or unverified sender/
   domain), `rejected` (validation or suppression list), `rate_limited` or
   `provider_unavailable`. The response never includes the address or provider error text.
3. Keycloak path: in the Keycloak admin console open realm **familyos → Realm settings →
   Email** and use **Test connection**, or register a throwaway account and confirm the
   verification email arrives.
4. Invitation failures are logged as `Family invite email delivery failed for invite
   {InviteId}: outcome {Outcome}` with the same outcome names.

## Private pre-launch subscription bypass

While FamilyOS is private, the owner can let households use every feature without a
membership by setting `BILLING_SUBSCRIPTION_BYPASS_ENABLED=true` in Portainer and
redeploying.

- The API enforces it (`Billing:SubscriptionBypass:Enabled`); no app build, local
  preference or hidden screen can turn it on.
- No Google Play purchase, token, entitlement or payment history is created. `/api/me`
  still reports `hasCoreEntitlement=false` and exposes household scope, so the app opens
  the household instead of checkout.
- Roles, consent, tenant isolation and deletion controls still apply.
- The API logs a `SUBSCRIPTION BYPASS ENABLED` warning at startup. Any value other than
  `true`/`false` stops the API from starting.

**Before public launch:** set `BILLING_SUBSCRIPTION_BYPASS_ENABLED=false` (or remove it),
redeploy, confirm the startup warning is gone, and confirm a household without a paid or
AlphaTesting membership is routed to checkout again.

## Firebase push notification credentials

The `familyos` GitOps stack reads Firebase values from its Portainer stack environment variables.
Add `FIREBASE_PROJECT_ID=familyos-65edf` and `FIREBASE_SERVICE_ACCOUNT_JSON_BASE64` (the
single-line Base64 encoding of the Firebase Admin SDK service-account JSON) under Stacks →
familyos → Environment variables. The checked-in Compose file maps these into the API
container. Never commit the Base64 value or put it in GitHub Actions build variables.
After saving the variables, trigger the stack's GitOps update/redeploy.

## Keycloak production database and realm

- PostgreSQL remains a single server/container with the existing `postgres_data` volume.
- FamilyOS API continues using the `familyos` database (`POSTGRES_DB`).
- A one-shot `keycloak-db-init` service idempotently creates a separate `keycloak` database on that same PostgreSQL server. It also works when the volume already exists; it does not reset or recreate the FamilyOS database.
- Keycloak uses the published `ghcr.io/tmassey1979/familyos-keycloak:latest` image, connects to `postgres:5432/keycloak`, and imports the `familyos` realm on first creation. Keycloak keeps its data in PostgreSQL, not its development H2 database.
- Keycloak's realm import is create-if-missing; it does not overwrite an already existing realm on later deploys. Existing Keycloak users/realm data are not deleted by this configuration.
- The Keycloak entrypoint applies runtime security defaults to existing realms on startup: optional TOTP policy (no forced enrollment) and Direct Access Grants disabled for `familyos-mobile`. It also retries and reads back non-secret SMTP fields after applying the Resend SMTP configuration. A warning in Keycloak logs means email verification/password recovery or a security default may not have been applied; check Portainer environment variables and container logs.
- The mobile client uses OIDC Authorization Code + PKCE. Do not re-enable password grants or add a client secret to the MAUI app.
- Optional TOTP is a user choice. Do not add `CONFIGURE_TOTP` as a required action or make OTP enrollment a condition of registration.
- The checked-in realm no longer seeds shared `password` demo accounts. New users register through the enabled realm registration flow.

## How CI and release work

A push to `main` starts one **FamilyOS Coordinated Release**:

1. Restore, build, and test the .NET 8 API/domain projects.
2. Run the MAUI design-system tests and Expo mobile TypeScript check.
3. Build and publish the API and Keycloak images to GHCR, tagged with the app version, source commit, and `latest`.
4. Build the versioned MAUI Android Release APK and calculate its SHA-256 checksum.
5. Deploy the Portainer stack only after all validation, image publishing, and APK creation succeed.
6. Require HTTP 200 from both the API health endpoint and Keycloak realm discovery endpoint.
7. Publish the APK as a GitHub Release only after deployment and both health checks pass.

A failed build, image push, deployment, or health check prevents the coordinated GitHub Release from being published. The coordinated workflow can also be started manually from the Actions tab on `main`.

## Manual redeploy

Actions → **Deploy stack (Portainer)** → Run workflow. This redeploys the currently configured Git stack; it does not build or publish new images. For a complete build-and-deploy cycle, run **FamilyOS Coordinated Release** instead.

## Notes

- The coordinated release workflow is the only workflow that builds and publishes the production API and Keycloak images.
- Environment variables (Postgres, RabbitMQ, Keycloak) are configured in the Portainer stack and must be preserved during redeployment.
- Never delete or recreate the existing PostgreSQL data volume or Traefik certificate volume as part of a routine release.
