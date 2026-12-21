# Observability (Prometheus, Grafana, client logs, PostHog)

## Prometheus + Grafana

- API exposes **Prometheus** metrics at `GET /metrics` (no auth; keep internal).
- `prometheus-net.AspNetCore` records HTTP via `UseHttpMetrics`.
- Client log batches increment `familyos_client_log_events_total{level,platform}`.

### Enable on the server

```bash
cd deploy/familyos
export GRAFANA_ADMIN_PASSWORD='strong-password'
docker compose --profile observability up -d
```

- Prometheus scrapes `api:5080/metrics`
- Grafana at `https://grafana.${DOMAIN}` (admin / `GRAFANA_ADMIN_PASSWORD`)

On ≤2GB RAM hosts, leave the profile off or use a larger instance.

### Env

```
GRAFANA_ADMIN_USER=admin
GRAFANA_ADMIN_PASSWORD=change-me
```

## Client log shipping (MAUI)

`POST /api/client-logs` accepts batched entries from the app.

- Auth optional (JWT preferred; anonymous allowed for pre-login failures).
- Logs appear in API **Serilog** as `[client] …`.
- Counts show up in Prometheus / Grafana.

MAUI `ClientLogService` buffers and flushes every ~20s (`Info` / `Warn` / `Error`).

## PostHog

Used for feature flags, product analytics, and exception capture when keys are set.

```
PostHog__ApiKey=phc_...
PostHog__Host=https://us.i.posthog.com
EXPO_PUBLIC_POSTHOG_KEY=phc_...
```

Without keys, PostHog calls no-op.

## Redaction (what never leaves the API)

`TelemetryRedactor` is an allowlist: request paths keep only lowercase route literals. Every other
segment becomes `{id}` (GUIDs), `{code}` (anything after `invites/`) or `{value}`. Invite codes are
bearer secrets carried in the URL, so this matters.

- Serilog: `RedactRequestPathEnricher` rewrites the `RequestPath` and `Path` properties on every
  event. ASP.NET Core adds the raw path to the logging scope of all logs written during a request.
  The request-completion log uses the redacted path too.
- Exception logs and problem details (`instance`) use the redacted path.
- PostHog `$exception` events send a pseudonymous `distinct_id` (truncated SHA-256 of the account
  subject), the exception type chain, stack frames without messages, and the redacted path.
  Exception messages are not sent, because they can contain database values or user input.
- Invite lookups no longer put the code in their not-found message.

`TelemetryRedactionIntegrationTests` captures every log event while invites are looked up and
accepted, and fails if a code appears. `TelemetryRedactorTests` covers paths, ids and exception
summaries.
