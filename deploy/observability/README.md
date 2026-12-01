# FamilyOS observability

FamilyOS already exposes Prometheus metrics at the API's internal `/metrics`
endpoint and provisions Grafana with a Prometheus datasource. The optional
`observability` Compose profile adds Loki for logs and Grafana Alloy for
Docker log collection.

## Enable in Portainer

1. Set a strong, unique `GRAFANA_ADMIN_PASSWORD` in the FamilyOS stack environment.
2. Enable the Compose profile named `observability` in the Portainer stack
   deployment settings (or use `docker compose --profile observability up -d`
   when deploying from the host).
3. Keep Grafana behind the existing HTTPS Traefik route at
   `https://grafana.<DOMAIN>`. Sign in with `GRAFANA_ADMIN_USER` and the
   password configured in the stack environment.
4. Open Grafana → Explore → Loki, or use the provisioned FamilyOS API dashboard
   and switch to the Loki datasource.

Alloy collects Docker logs for FamilyOS, PostgreSQL, Keycloak, RabbitMQ, and
Traefik containers. Loki retains logs for 14 days. Prometheus retains metrics
for 15 days.

## AWS / host requirements

This stack is designed for the existing EC2 + Docker/Portainer deployment. If
FamilyOS is already running on that host, observability does not require a new
EC2 instance, load balancer, NAT gateway, IAM role, or managed AWS service.

Before enabling the profile:

1. Add a DNS record for `grafana.<DOMAIN>` pointing to the same public IP
   already used by the existing Traefik HTTPS routes. If DNS is hosted in
   Route 53, create an A record (and AAAA only if IPv6 is configured).
2. Confirm the EC2 security group allows inbound TCP 80 and 443 for Traefik.
   Keep 3100 (Loki), 9090 (Prometheus), and 12345 (Alloy UI/API) closed to the
   internet; this Compose file does not publish those ports.
3. Set `GRAFANA_ADMIN_PASSWORD` to a strong, unique secret in the Portainer
   stack environment. The Compose file now refuses to start Grafana if it is
   missing. Do not commit this value to Git.
4. Ensure the EC2/EBS volume has room for the additional Docker images and
   persistent Loki, Grafana, Prometheus, and Alloy data. Loki retention is
   configured for 14 days; monitor disk usage and snapshot/backup persistent
   volumes according to your recovery requirements.
5. Keep the existing Docker network named `proxy` and the existing Traefik
   certificate resolver available. No separate AWS certificate is required
   when Traefik already provisions certificates for the other FamilyOS hosts.

No extra AWS IAM permissions are needed for this Compose-based setup. Alloy
reads the local Docker socket; it does not call AWS APIs. If you later move
logs to CloudWatch, that is a separate architecture and would require an
instance/task role and CloudWatch log-group configuration.

## Network and security

- Grafana is the only observability service exposed through Traefik.
- Prometheus, Loki, and Alloy have no published host ports and are attached
  only to the internal Compose network.
- Do not publish Loki's port 3100 or Prometheus's port 9090 to the internet.
- Alloy needs access to the Docker daemon socket to discover/read container
  logs. Although mounted read-only, the Docker socket API is highly privileged;
  treat the Alloy container and its configuration as trusted infrastructure.
- Logs can contain identifiers, request paths, exception details, and other
  operational data. Do not add request bodies, access tokens, cookies, or
  personal/family content to application logs.

## Access for automated diagnosis

Grafana/Loki is useful for humans, but ChatGPT cannot automatically read a
private Loki instance just because Grafana has a public hostname. The safer
automation path is a narrowly scoped, read-only log-query endpoint or MCP
connector protected by authentication and restricted to selected labels/time
windows. Until that exists, export the relevant Loki query results as JSON or
plain text and attach/paste them into the conversation. Never make Loki
unauthenticated or publicly accessible to provide log access.
