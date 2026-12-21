# Family OS

**Make the next meaningful action obvious.**

Household management app: ASP.NET Core API + .NET MAUI mobile, PostgreSQL, optional RabbitMQ, Keycloak, and optional observability.

## Quick start (local Docker)

```bash
git clone https://github.com/tmassey1979/FamilyOS.git
cd FamilyOS
chmod +x scripts/dev-up.sh
./scripts/dev-up.sh
```

Or: `docker compose up --build -d`

| Service | URL |
|---------|-----|
| API / Swagger | http://localhost:5080/swagger |
| Health | http://localhost:5080/health |
| Keycloak | http://localhost:8080 (admin / admin) |
| RabbitMQ | http://localhost:15672 |
| Postgres | localhost:5432 |

Dev auth: send header `X-Dev-User: terry.owner` (or `michelle.adult`, `mia.teen`, `eli.child`).

---

## Production (AWS + Traefik + Portainer)

**Live host (no purchased domain — sslip.io):**

| Service | URL |
|---------|-----|
| API health | https://api.18.226.226.118.sslip.io/health |
| **Swagger** | https://api.18.226.226.118.sslip.io/swagger |
| Keycloak | https://auth.18.226.226.118.sslip.io |
| Portainer | https://portainer.18.226.226.118.sslip.io |
| Traefik | https://traefik.18.226.226.118.sslip.io |
| Grafana (observability profile) | https://grafana.18.226.226.118.sslip.io |

EC2: `ec2-18-226-226-118.us-east-2.compute.amazonaws.com` · private `172.31.3.91`  
App path on server: `/opt/familyos`

### Bootstrap a new server

```bash
curl -fsSL https://raw.githubusercontent.com/tmassey1979/FamilyOS/main/deploy/setup-server.sh -o /tmp/setup.sh
sudo bash /tmp/setup.sh --domain 18.226.226.118.sslip.io --email you@example.com
```

See `deploy/AWS.md` for security groups (22, 80, 443), swap, and DNS.

### Observability (optional)

The `observability` Compose profile adds Prometheus, Loki, Alloy, and Grafana.
Only Grafana is exposed through Traefik; Loki, Prometheus, and Alloy remain
internal. For Portainer, set `GRAFANA_ADMIN_PASSWORD` as a stack environment
variable before enabling the profile. Portainer Git stacks do not automatically
load `deploy/familyos/.env`. A placeholder fallback prevents a missing
variable from blocking the core stack, but it must be replaced with a strong
unique password before Grafana is enabled. See
[`deploy/observability/README.md`](deploy/observability/README.md).

### Compose layouts

| Path | Purpose |
|------|---------|
| `deploy/traefik/` | Traefik + Portainer (`proxy` network) |
| `deploy/familyos/` | API, Postgres, RabbitMQ, Keycloak |
| `deploy/familyos/.env` | Secrets on server only (not in git) |
| `deploy/traefik/dynamic/routes.yml` | File routes (Docker Engine 29 + Traefik) |

The MAUI Android client points at the production API configured in `src/FamilyOS.Maui`.

---

## Continuous deploy (GitHub Actions → Portainer)

After a **green build on `main`** and after **Release**, Actions runs **Deploy stack (Portainer)**.

Workflow: `.github/workflows/deploy-stack.yml` · details: `deploy/PORTAINER_CD.md`

| Trigger | Redeploy? |
|---------|-----------|
| Push to **`main`** (CI after build-and-test) | Yes |
| **Release** workflow | Yes |
| `develop` / PRs | No |

### GitHub Actions secrets

**Portainer (preferred)**

| Secret | Value |
|--------|--------|
| `PORTAINER_WEBHOOK_URL` | Stack webhook URL from Portainer |
| *or* `PORTAINER_URL` + `PORTAINER_API_KEY` + `PORTAINER_STACK_ID` | API redeploy |
| `PORTAINER_ENDPOINT_ID` | Usually `1` or `3` |

**SSH fallback**

| Secret | Value |
|--------|--------|
| `DEPLOY_SSH_HOST` | `ubuntu@18.226.226.118` |
| `DEPLOY_SSH_KEY` | PEM private key |

Until Portainer/SSH secrets exist, the deploy job **warns and skips** (does not fail CI).

---

## Mobile (MAUI)

FamilyOS has one supported client: the .NET MAUI Android app in `src/FamilyOS.Maui`.
The retired Expo/React Native app and its EAS tooling were removed (#55, decision #28).

- Brand artwork lives in `branding/` (see `branding/README.md`); `scripts/expand-maui-graphics.py`
  and `scripts/stage-maui-brand-assets.sh` generate the MAUI icons, splash and logos from it.
- The signed release APK is built by **FamilyOS Coordinated Release** (`familyos-release.yml`).

---

## Versioning & CI

- **CI** (`ci.yml`): restore, build, test, coverage, MAUI Android APK build; on `main` → Portainer redeploy
- **Release** (`familyos-release.yml`): validation, images, signed MAUI APK, Portainer redeploy, GitHub Release
- **Deploy stack**: manual or called from CI/Release

Docs: `ROADMAP.md`, `FEATURE_STORIES.md`, `deploy/AWS.md`, `deploy/PORTAINER_CD.md`
