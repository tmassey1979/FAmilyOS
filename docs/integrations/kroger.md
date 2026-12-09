# Kroger integration

FamilyOS uses Kroger's self-service Public APIs through a server-side .NET client.

## Supported API surfaces

- OAuth 2.0 client-credentials flow for application-level catalog and store data.
- OAuth 2.0 authorization-code flow with PKCE and refresh-token exchange for shopper-authorized operations.
- Products: search and product details.
- Locations: search and location details.
- Chains and departments: list and detail lookups.
- Identity: authenticated shopper profile.
- Cart: add UPC/quantity items to the authenticated shopper's cart.

FamilyOS currently exposes authenticated catalog and store-discovery proxy endpoints at `GET /api/kroger/status`, `GET /api/kroger/products`, `GET /api/kroger/products/{productId}`, `GET /api/kroger/locations`, and `GET /api/kroger/locations/{locationId}`. The Shopping page can find nearby stores by ZIP code, select a store, search products for that store, and add selected items to the household procurement list. This does not yet link a shopper account or write to a Kroger cart.

Partner-only APIs (for example partner catalog, delivery reservations/slots, locker and order-validation workflows) are not implied by Public API credentials. Add those only when Kroger has explicitly enabled the corresponding Partner API products and contract.

## API host configuration

Set these values on the API host's secret/configuration provider. Never put the client secret in MAUI/mobile configuration or source control.

- `Kroger:ClientId`
- `Kroger:ClientSecret`
- `Kroger:RedirectUri` (must exactly match the registered Kroger redirect URI; reserved for the shopper-linking flow)
- Optional: `Kroger:ApiBaseUrl` (defaults to `https://api.kroger.com/v1/`)
- Optional: `Kroger:AuthorizationBaseUrl` (defaults to `https://api.kroger.com/v1/connect/oauth2/`)

The production Docker stack maps `KROGER_CLIENT_ID`, `KROGER_CLIENT_SECRET`, and `KROGER_REDIRECT_URI` from the deployment environment to these API settings. Add them to the API service's Portainer environment; do not add them to the MAUI app or commit real values to `.env` files.

The shopper authorization flow must be initiated by an authenticated FamilyOS member. Generate a cryptographically random state and PKCE verifier/challenge, bind the state and verifier to that member, validate state on callback, and exchange the code server-side. Encrypt refresh tokens at rest and never log authorization codes, access tokens, refresh tokens, or client secrets.

The client exposes shopper token exchange/refresh and shopper endpoints but intentionally does not persist member tokens. Token persistence and the FamilyOS callback/consent UX must use the existing protected-token storage pattern and be implemented with the account-linking workflow.

## Notes

Kroger's Public API does not provide checkout/payment. Cart-add only changes the authenticated shopper's Kroger cart; the shopper completes checkout in Kroger's own experience. Product and location results are returned as `JsonDocument` so Kroger can add response fields without breaking FamilyOS DTO deserialization.
