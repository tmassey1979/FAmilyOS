# FamilyOS observability

The API exposes Prometheus metrics on its internal `/metrics` endpoint.
The optional Compose `observability` profile adds Prometheus, Loki, Grafana
Alloy, and Grafana. Grafana is the only observability service exposed through
Traefik.

## Portainer deployment

Portainer Git stacks do not automatically import `deploy/familyos/.env`.
Add the following stack environment variables in **Portainer → Stacks →
familyos → Editor / Environment variables** before deploying the optional
observability profile:

| Variable | Required value |
|---|---|
| `GRAFANA_ADMIN_USER` | Admin username (for example, `admin`) |
| `GRAFANA_ADMIN_PASSWORD` | A strong, unique password; do not use the checked-in placeholder |

The Compose file now has a placeholder fallback so a missing Grafana variable
does not prevent Portainer from parsing/deploying the core API, database, and
Keycloak services. **That fallback is not a production credential. Replace it
before enabling or exposing Grafana.**

Enable the Compose profile named `observability` in the Portainer stack
deployment settings. If deploying from the host, use:

```bash
docker compose --env-file deploy/familyos/.env \
  -f deploy/familyos/docker-compose.yml \
  --profile observability up -d
```

## Traefik and DNS

For the existing sslip.io host, the static Traefik file now includes:

- `https://grafana.18.226.226.118.sslip.io` → `familyos-grafana-1:3000`

For a custom domain, create an A record for `grafana.<DOMAIN>` pointing to
the same public IP as the existing API and Keycloak routes, and add the
equivalent router/service to `deploy/traefik/dynamic/routes.yml`. Traefik
must share the external Docker network named `proxy` with the Grafana
container. The Compose Docker labels also define the Grafana router for
installations where the Docker provider is working.

Do not expose Loki (3100), Prometheus (9090), or Alloy (12345) publicly.
They remain on the internal Compose network.

## What the containers do

- **Prometheus** scrapes API metrics and retains them for 15 days.
- **Loki** stores container logs for 14 days.
- **Alloy** reads Docker container logs and forwards them to Loki.
- **Grafana** presents dashboards and Explore queries using the provisioned
  Prometheus and Loki datasources.

The Alloy Docker socket mount is highly privileged even when mounted read-only.
Treat Alloy and its configuration as trusted infrastructure. Logs should not
contain request bodies, tokens, cookies, or family/personal content.

## AWS / host requirements

This uses the existing EC2 + Docker/Portainer host. No new EC2 instance,
load balancer, NAT gateway, IAM role, or managed AWS service is required.

1. Add the `grafana` DNS host (Route 53 A record or sslip.io equivalent) to
   the same public IP as the existing services.
2. Keep inbound TCP 80 and 443 open for Traefik. Do not open 3100, 9090, or
   12345 in the EC2 security group.
3. Ensure the EBS volume has room for the additional images and persistent
   Loki/Grafana/Prometheus/Alloy data. Monitor disk use and back up volumes.
4. Keep the existing `proxy` Docker network and Traefik certificate resolver.

No AWS IAM permissions are needed for this Compose-based setup. If logs are
later moved to CloudWatch, that is a separate architecture.

## Automated diagnosis

A public Grafana hostname does not grant ChatGPT access to a private Loki
instance. The safe future integration is an authenticated, narrowly scoped,
read-only log-query endpoint or MCP connector. Until that exists, export
relevant Loki query results as JSON or text and attach/paste them into the
conversation. Never expose Loki unauthenticated to the internet.
