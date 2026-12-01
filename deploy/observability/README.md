# FamilyOS observability

The API exposes Prometheus metrics on its internal `/metrics` endpoint.
The optional Compose `observability` profile adds Prometheus, Alertmanager, Loki,
Grafana Alloy, and Grafana. Grafana is the only observability service exposed through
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

## Bind-mount validation and Portainer recovery

All repository-backed file and directory mounts in the production Compose file use
long bind syntax with `bind.create_host_path: false`. This prevents Docker Compose
from silently creating a directory when a configuration file is missing, which
otherwise produces the confusing "not a directory" OCI mount error on the next
deployment.

The source paths are now vendored beside the Portainer Compose file under
`deploy/familyos/observability/`. For example,
`./observability/alertmanager.yml` resolves within the stack checkout itself.
This avoids relying on Portainer resolving sibling repository directories when
it checks out a Git stack. The CI workflow runs
`scripts/validate-observability-mounts.sh` to confirm every repository-backed
observability source exists and is the expected file or directory type.

If a previous deployment already created a directory named
`alertmanager.yml` (or another config filename) in Portainer's Git checkout,
the new strict bind will correctly refuse to mount it. In Portainer, force-pull
the stack repository to refresh the checkout. If the bad directory remains,
remove only that incorrectly typed path from the stack's generated checkout,
then redeploy. Do not remove the named Docker volumes; they contain persistent
metrics, logs, and Grafana state.

## Provisioned Grafana dashboards

Grafana automatically loads the JSON dashboards from
`deploy/observability/grafana/dashboards` into the **FamilyOS** folder.
The dashboards refresh every 30 seconds and are version-controlled with the
deployment:

- **FamilyOS — API Operations**: scrape health, request throughput, 5xx rate,
  client error-event rate, HTTP latency percentiles, response codes, and API
  process working-set memory.
- **FamilyOS — Client Diagnostics**: client log-event rates by severity and
  platform, including warning and error trends.
- **FamilyOS — Container Logs**: live Loki log views for all collected
  containers, errors/exceptions, the FamilyOS API, and infrastructure
  services (Postgres, Keycloak, Traefik, and RabbitMQ).
- **FamilyOS — Infrastructure Health**: host CPU, memory, filesystem, disk I/O,
  and network; top container CPU/memory; PostgreSQL connections and transaction rates.

The infrastructure dashboard adds Node Exporter (host metrics), cAdvisor
(container metrics), PostgreSQL Exporter (database metrics), and Keycloak's
management metrics endpoint. These exporters are internal-only and are included
when the `observability` Compose profile is enabled. cAdvisor requires broad
read access to Docker host filesystem and kernel paths; treat it as privileged
infrastructure and review the mounts before enabling it. PostgreSQL Exporter
uses the configured PostgreSQL application credentials; for hardened production
use, replace these with a dedicated least-privilege monitoring role.

The log dashboards depend on Alloy's `job="docker"` and `container` labels.
Client diagnostics use the bounded `level` and `platform` labels emitted by
`familyos_client_log_events_total`. Metrics panels may be empty until the API
has received traffic and client log batches.

## Alerting

Prometheus evaluates the rules in `alerts/familyos.yml` every 30 seconds and
sends firing/resolved alerts to the internal Alertmanager service. Rules cover
API availability, metrics exporter availability, PostgreSQL exporter
availability, low host disk space, high host memory, PostgreSQL connection
saturation, and elevated API 5xx error rate.

Alertmanager groups and deduplicates alerts. Its current receiver is deliberately
a no-op: alerts are visible in Prometheus and Alertmanager, but no email, SMS,
or webhook is sent until an operator configures an approved destination and
credentials. This avoids sending operational metadata to an unapproved
third-party endpoint. Add a real receiver after choosing the notification
destination and storing credentials through Portainer's secret-management
process; never commit SMTP passwords or webhook tokens to Git. Alertmanager
is internal-only and is not exposed through Traefik.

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
