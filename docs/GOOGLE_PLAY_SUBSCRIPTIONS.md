# Google Play subscriptions and onboarding

## Product catalogue

FamilyOS requires the Core subscription. The household owner can add either optional module or both:

| Product | Monthly | Annual |
| --- | ---: | ---: |
| Core | $9.99 | $89.00 |
| Location | $4.99 | $39.00 |
| Finance software | $5.99 | $49.00 |
| Location + Finance bundle | $8.99 | $79.00 |

The bundle replaces the two individual add-ons; it is not stacked on top of them. Core plus both modules is therefore $18.98/month or $168/year. Core plus Location is $14.98/month or $128/year. Core plus Finance is $15.98/month or $138/year.

There is no free-forever tier. The currently documented 30-day trial applies to Core. Optional modules are not part of the trial unless a separate Play offer explicitly includes them.

## Android purchase provider

Google Play Billing is the only in-app purchase provider in this Android implementation. Stripe is out of scope. Do not enable checkout until the corresponding subscriptions and base plans have been created in Play Console and their exact product/base-plan/offer identifiers are supplied through deployment configuration.

The mobile client may launch a Play purchase flow and submit the resulting purchase token, but it must never grant entitlements itself. The API must verify purchase tokens with the Google Play Developer API using server-held credentials, persist the verified purchase and derive the household's effective entitlements from verified state.

## Entitlement model

- Core is mandatory for an active paid household.
- Location and Finance are independent optional entitlements.
- The Location + Finance bundle grants both optional entitlements and replaces separate add-on purchases.
- Entitlements belong to the household subscription owner and are shared with active household members according to household membership/authorization rules.
- Feature availability, role authorization and member consent are separate checks. A paid Location entitlement must never enable location sharing without each member's explicit, revocable consent.
- Expired, refunded, revoked or otherwise invalid purchases must remove the corresponding entitlement after server verification and lifecycle processing.
- Support restore purchases, renewals, cancellation, grace period, billing retry, refunds/revocations and expiration. Cancellation does not immediately remove access while the verified paid period remains active.

## Onboarding sequence

1. Authenticate the user.
2. The owner creates the household shell. Household creation does not require a subscription or purchase token.
3. Immediately after successful creation, show Core plan and monthly/annual billing choices, with the 30-day Core trial terms clearly visible when eligible.
4. Allow the owner to select Location, Finance, or the combined add-on bundle.
5. Display the full recurring price, trial scope, renewal date/terms and selected modules before opening Google Play Billing.
6. Complete and verify the purchase with the API. Pending/failed verification does not grant paid access.
7. Unlock household features only after the API confirms the household's Core entitlement; keep the subscription/billing recovery screen available until then.
8. Existing subscribers can restore/refresh purchases and continue without purchasing again.

A household shell may exist before payment, but paid household APIs, realtime, avatars and feature data remain locked until server verification succeeds. The owner must be able to reach the subscription and restore flow without exposing household data.

## Current release safety gate

Until the server-side Google Play verifier and persisted entitlement service are implemented, non-Development environments fail closed for paid household access. `BillingNotConfiguredAccessMiddleware` returns HTTP 503 with code `billing_not_configured` for `/api/*` except authenticated `GET /api/me` identity/bootstrap and authenticated `POST /api/family` household-shell creation; it also blocks realtime `/hubs/*` and `/avatars/*`. In gated environments, `/api/me` returns the authenticated user's identity plus non-sensitive `HasHousehold` and `HasCoreEntitlement` flags, but deliberately withholds household/member/role identifiers and scope. MAUI can therefore resume the subscription screen after process death without restoring an offline household shell or exposing cached family/financial data. This protects existing household data while allowing the owner to create the household shell before subscribing. The `POST /api/family` endpoint is authenticated and creates no paid entitlement. Development remains available for local work and integration tests. Do not enable production household access by setting a permissive environment variable; replace this gate only with verified Core entitlement enforcement across API, realtime and private media.

## Settings and family reset

The existing Settings page already exposes an owner-only, double-confirmed **Reset family data** action. Keep that action. The server-side reset must erase household-owned records and detach the user's current household membership, while preserving:
- the user's authentication account and identity-provider account;
- verified Google Play purchase records, subscription ownership and billing audit history;
- the active subscription and effective entitlements, unless the owner separately cancels the subscription through Google Play.

After reset, the authenticated user returns to onboarding and can create a new household or join an existing one. Subscription ownership/transfer rules must be enforced server-side; a reset must not silently cancel or discard a paid subscription.

## Required configuration before live purchases

- Google Play Console subscription product IDs, base-plan IDs and offer IDs for monthly/annual Core, Location, Finance and bundle products.
- Core trial offer configuration (30 days) and eligibility rules.
- Google Play Developer API service-account credentials stored as server secrets with least privilege.
- Play package name and service-account access to the app's subscriptions.
- License testers and internal testing track configuration.

Never commit service-account JSON, private keys, purchase tokens or other billing secrets. Never invent product identifiers or assume Play Console products exist.

## Release gates

- Unit/integration tests prove invalid tokens cannot grant entitlements.
- Tests cover household sharing, restore, renewals, cancellation, grace period, billing retry, refund/revocation, expiration and trial eligibility.
- Tests prove reset preserves authentication and verified subscription ownership while deleting household data.
- Google Play license-test purchases pass on an app installed from an eligible Play test track.
- Legal terms, privacy policy, support/refund contact and clear renewal disclosures are ready before commercial activation.
