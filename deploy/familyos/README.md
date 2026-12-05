# FamilyOS production deployment

The production Compose stack expects an external Docker network named `proxy` and a reverse proxy (Traefik) attached to it.

## Required environment

Set the production secrets and domain in the deployment environment before running Compose:

- `DOMAIN`
- `POSTGRES_PASSWORD`
- `KEYCLOAK_ADMIN_PASSWORD`
- `GRAFANA_ADMIN_PASSWORD`
- `FORWARDED_HEADERS_KNOWN_NETWORKS`

If the optional `messaging` profile is enabled, also set `RABBITMQ_PASSWORD`.

The API only trusts forwarded headers from explicitly configured proxy networks. Determine the subnet assigned to the external Docker proxy network on the deployment host:

```sh
docker network inspect proxy --format '{{(index .IPAM.Config 0).Subnet}}'
```

Set `FORWARDED_HEADERS_KNOWN_NETWORKS` to that CIDR (for example, the subnet returned by the command). Do not copy an example subnet blindly: use the actual network range from the deployment host. If the proxy network has multiple CIDRs, configure all of them using the corresponding `ForwardedHeaders__KnownNetworks__N` environment keys.

Production demo seeding is disabled by default. Enable it only for a deliberate, reviewed deployment by setting `SEED_ENABLED=true`.
