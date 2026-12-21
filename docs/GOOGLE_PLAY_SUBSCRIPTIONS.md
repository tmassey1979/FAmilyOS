# Google Play subscriptions and onboarding

## Product catalogue

FamilyOS sells exactly one membership product. It grants the complete FamilyOS feature set to the household; there are no separately priced Core, Location, Finance, or bundle products.

| Billing choice | Target U.S. price |
| --- | ---: |
| Monthly | $9.99/month |
| Annual | $109.89/year |

The annual target is $9.99 less than twelve monthly payments ($119.88). These are the current U.S. commercial targets, not values to hard-code in the app. Create one Google Play subscription product with monthly and annual base plans, configure the annual price accordingly, and query Google Play on-device for the purchaser’s exact localized recurring price. The app displays both localized prices and the actual calculated annual savings. Checkout remains disabled unless both base plans and both localized prices are available.

Every membership grants the `core`, `location`, and `finance` entitlement keys together so existing API route gates continue to protect the relevant feature areas under the single membership. Role authorization, member privacy and location consent remain independent of paid membership.

Do not expose separate module products in the public catalog. The server catalog must return exactly one configured product whose entitlement set is `core,location,finance`; purchase verification rejects product mappings that do not grant that complete set.
## Promotional full-access referral

The `AlphaTesting` referral code is `alphatesting` (case-insensitive). Configure it only in the deployment environment as `BILLING_REFERRAL_ALPHATESTING_CODE=alphatesting`; the code is intentionally not committed to public source configuration. It is redeemed by the authenticated household owner through `POST /api/billing/referrals/redeem` after household creation. The API validates the code server-side, stores only a SHA-256 code hash in an append-only household redemption record, and grants `core`, `location`, and `finance` as active, non-expiring entitlements. No Google Play purchase record or payment is created.

Redemption is idempotent per household and code. The same household can retry safely; the same code can be used by other eligible households. The app requires legal agreement acceptance before applying the code. The referral redemption endpoint remains available before the household has a paid membership, but it requires an authenticated household owner. Redemption does not cancel an existing Google Play subscription or refund prior charges; users must manage any existing Play subscription separately.
## Android purchase provider

Google Play Billing is the only in-app purchase provider in this Android implementation. Stripe is out of scope. Do not enable checkout until the corresponding subscriptions and base plans have been created in Play Console and their exact product/base-plan/offer identifiers are supplied through deployment configuration.

The mobile client may launch a Play purchase flow and submit the resulting purchase token, but it must never grant entitlements itself. The API must verify purchase tokens with the Google Play Developer API using server-held credentials, persist the verified purchase and derive the household's effective entitlements from verified state.

Android Release checkout and restore are now wired:
- The owner reads the non-secret configured single-membership catalog from `GET /api/billing/google-play/catalog`; the app queries Google Play for both localized recurring prices and eligible offer tokens. The server returns exactly one product only when it grants `core`, `location`, and `finance` together.
- The app starts Play checkout with the selected base-plan/offer token and the shared obfuscated FamilyOS account binding. It sends the resulting purchase token to `POST /api/billing/google-play/verify`; the server verifies, acknowledges and persists the purchase before access is granted.
- Pending transactions do not grant access. The Restore purchases action queries current Play-owned subscriptions and re-submits matching tokens for server verification. Repeated verification is safe because the server enforces unique token hashes and account/household ownership.
- The single membership is purchased once and grants all three compatibility entitlement keys in the same verified transaction.
- The Debug-only demo never calls Play or grants a server entitlement. It displays no simulated price. Android Release uses the localized recurring prices returned by Google Play. Non-Android Release remains fail-closed until a platform store provider is implemented.

Live Play checkout is not yet testable: the Play Console developer account, subscription products/base plans/offers, service-account access and deployment secrets have not been configured. The one-time $25 developer registration is an external prerequisite.

## Server-side purchase verification endpoint

The API now exposes the owner-authenticated `POST /api/billing/google-play/verify` endpoint. Its request body is `{ "purchaseToken": "<Google Play purchase token>" }`. The endpoint calls the Android Publisher subscriptions v2 API using server-held service-account credentials; client-reported product, price, purchase state and expiry are never accepted as evidence.

Configure these deployment values before enabling verification:

- `Billing__GooglePlay__PackageName`: the exact Android application ID registered in Play Console.
- `Billing__GooglePlay__ServiceAccountJson`: the complete service-account JSON as a deployment secret. Enable the Android Publisher API and grant this account the minimum Play Console permissions needed to view and acknowledge subscriptions.
- `Billing__GooglePlay__Products__<membership-product-id>__Entitlements`: exactly `core,location,finance`; the single product must grant all feature compatibility keys together.
- `Billing__GooglePlay__Products__<exact-product-id>__BasePlans`: comma-separated exact base-plan IDs allowed for that product. At least one must be configured and the verified purchase must match it.
- `Billing__GooglePlay__Products__<exact-product-id>__MonthlyBasePlanId` and `...__AnnualBasePlanId`: exact configured base-plan IDs for the corresponding cadence; these are returned to the mobile checkout client.
- `Billing__GooglePlay__Products__<exact-product-id>__Offers`: server-side allowlist of every offer ID that may be verified, including hidden referral offers. Never return this full list from the public catalog.
- `Billing__GooglePlay__Products__<exact-product-id>__PublicOffers`: optional allowlist of offer IDs safe to expose in the authenticated public product catalog.
- `Billing__GooglePlay__Products__<exact-product-id>__TrialOfferId`: optional membership trial offer ID; include it in the server-side `Offers` allowlist. The catalog may return this one explicitly configured public trial offer.

Add only exact product, base-plan and offer IDs created in Play Console; do not infer or invent IDs. Every product mapping must explicitly define its entitlement and base-plan allowlists.
- `Billing__DataProtection__Enabled=true` plus the persistent key-ring and certificate settings in the section above. Verification refuses to persist a purchase if token protection is unavailable.

The Android Release client uses Plugin.InAppBilling 11.0.1 and sets `obfuscatedAccountId` to the lowercase hexadecimal SHA-256 hash of the signed-in FamilyOS user's GUID formatted with `N` (32-character, no-hyphen form). The API and Android client share `GooglePlayAccountBinding`, and the server independently compares the value with Google's `externalAccountIdentifiers.obfuscatedExternalAccountId`. Do not use email addresses, names or other personal data for this binding.

The endpoint is restricted to the authenticated household owner. It accepts only the configured single-membership product with exactly one configured subscription line item, all three membership compatibility entitlements, a recognized acknowledgement state and an unexpired Google subscription in ACTIVE, IN_GRACE_PERIOD or CANCELED state (cancellation retains access only through the verified paid expiry). Pending acknowledgement is completed server-side before entitlement persistence. A purchase token already claimed by another user or household is rejected. Only the encrypted token and its one-way hash are persisted; raw tokens are not returned or logged.

This endpoint is the verification foundation, not the complete billing lifecycle. The release middleware now enforces an active, current FamilyOS membership entitlement for protected household API, realtime and private-media access in non-Development environments. It additionally requires the Finance entitlement for `/api/finance/*` and the Location entitlement for `/api/location/*` and `/api/checkins*`. These mappings were reviewed against the current API controllers: FinanceController is under `/api/finance`, LocationController is under `/api/location`, and CheckInsController is under `/api/checkins`; no additional Finance or Location controller routes were found. The chat hub and avatar media remain membership household surfaces. New feature endpoints must update this mapping before release. Lifecycle changes are applied from Real-time Developer Notifications (see below) and, for lapsed households, at sign-in through `/api/me` reconciliation. Android Release now uses the real Play purchase provider; the local MAUI demo provider is Debug-only and must never be treated as a real Play purchase.

## Entitlement model

- The `core` key is the required household membership gate.
- The single paid membership grants `core`, `location`, and `finance` together. Location and Finance keys remain only as route-level compatibility checks; they are never sold separately.
- Entitlements belong to the household subscription owner and are shared with active household members according to household membership/authorization rules.
- Feature availability, role authorization and member consent are separate checks. A membership must never enable location sharing without each member's explicit, revocable consent.
- Expired, refunded, revoked or otherwise invalid purchases must remove the membership entitlement after server verification and lifecycle processing.
- Support restore purchases, renewals, cancellation, grace period, billing retry, refunds/revocations and expiration. Cancellation does not immediately remove access while the verified paid period remains active.
## Onboarding sequence

1. Authenticate the user.
2. The owner creates the household shell. Household creation does not require a subscription or purchase token.
3. Immediately after successful creation, show one FamilyOS membership with monthly or annual billing choices. Display exact localized recurring prices, calculated annual savings, trial/introductory terms if configured, and renewal terms.
4. Show one feature overview with separate sections for included-now features and roadmap items.
5. Require the user to review the linked legal agreements and explicitly accept them before checkout. Location and Safety consent remains separate, optional and revocable.
6. Complete and verify the purchase with the API. Pending/failed verification does not grant paid access.
7. Unlock household features only after the API confirms the household's full-access membership entitlement; keep the subscription/billing recovery screen available until then.
8. Existing subscribers can restore/refresh purchases and continue without purchasing again.

A household shell may exist before payment, but paid household APIs, realtime, avatars and feature data remain locked until server verification succeeds. The owner must be able to reach the subscription and restore flow without exposing household data.

## Current release safety gate

Non-Development environments now enforce the server-owned Core entitlement rather than applying a blanket billing-offline block. For household API, realtime and private-avatar requests, `BillingNotConfiguredAccessMiddleware` requires an authenticated user with active household membership and an active `core` entitlement whose validity window includes the current UTC time. The entitlement must belong to that exact household; a client plan flag, another household's purchase or an expired/future entitlement does not grant access. Requests without access receive HTTP 403 with a stable reason code. Development remains permissive for local work and integration tests.

The owner-only `GET /api/billing/google-play/catalog` endpoint is available before the first purchase so the MAUI client can discover configured product IDs, monthly/annual base-plan IDs, explicitly public offer IDs and entitlement mappings. It returns no service-account or token-protection secrets and fails closed when billing configuration is incomplete. Prices and currency must be queried from Google Play on-device so they are localized to the purchaser.

The authenticated onboarding exceptions remain narrow: `GET /api/me` identity/bootstrap, `POST /api/family` household-shell creation, owner-confirmed `POST /api/family/reset` data deletion, owner-authorized `POST /api/billing/google-play/verify` purchase verification, and `POST /api/invites/{code}/accept`. Family reset remains available even after subscription expiry so owners can delete household data. Invite acceptance happens before the invitee has a household membership, so the gate resolves the invite and verifies that its target household has an active membership entitlement before allowing the handler to run; unknown or closed invites continue to the handler for its normal not-found/closed response. The explicit anonymous endpoints for invite preview, pre-login client-log ingestion and the signed Google Calendar OAuth callback remain available; the OAuth callback still validates its signed, time-limited state. Health/metrics endpoints remain outside the household billing gate.

This is the household membership access gate, not the complete subscription lifecycle. The full-access membership grants all three route compatibility keys; Finance and Location routes continue to check their respective keys as an additional consistency guard. Current controller route coverage was audited; new feature endpoints must update the route mapping. Renewal, cancellation, account hold, pause, expiry and revocation are applied from RTDN and sign-in reconciliation by re-verifying with Google; end-to-end Play sandbox acceptance of each transition remains outstanding. Android Release checkout is wired but fails closed without the required Play configuration. Do not treat it as production-ready until lifecycle controls and end-to-end Play sandbox acceptance are complete.
 
## Settings and family reset

The existing Settings page already exposes an owner-only, double-confirmed **Reset family data** action. Keep that action. The server-side reset must erase household-owned records and detach the user's current household membership, while preserving:
- the user's authentication account and identity-provider account;
- verified Google Play purchase records, subscription ownership and billing audit history;
- the verified entitlement history and its validity window.

The old family row is retained as a soft-deleted billing ownership anchor. It is excluded from normal family queries, but must not be physically deleted while purchase or entitlement records reference it. Reset does not cancel the Google Play subscription. The retained entitlement is not automatically transferred to a newly created household: restore/transfer must be an explicit server-side operation that re-verifies the purchase, enforces account ownership and atomically attaches the entitlement to the new household.

After reset, the authenticated user returns to onboarding and can create a new household or join an existing one. Subscription ownership/transfer rules must be enforced server-side; a reset must not silently cancel or discard a paid subscription.

## Durable purchase-token encryption key ring

Before any purchase token is persisted, configure the API with all of the following deployment settings:

- `Billing__DataProtection__Enabled=true`
- `Billing__DataProtection__KeyRingPath` set to an absolute directory on a persistent, access-controlled volume shared by every API replica that must decrypt the same records.
- `Billing__DataProtection__CertificatePath` set to an absolute path to a mounted, currently valid PFX certificate containing an RSA private key.
- `Billing__DataProtection__CertificatePassword` supplied from the deployment secret store (never committed to source control).

The API intentionally fails startup if protection is enabled but the key-ring mount, certificate file, or certificate private key is missing. With protection disabled, the purchase-token protector is not registered. The key-ring directory must be backed up and access restricted to the API identity; ephemeral container storage is not acceptable. Certificate renewal must overlap old/new key availability so existing protected tokens remain decryptable; do not delete old Data Protection keys or their wrapping certificates while purchase records still depend on them. This configuration only establishes durable encryption infrastructure; it does not verify purchases or grant entitlements.

## Real-time Developer Notifications (RTDN)

Google Play publishes subscription lifecycle events (renewal, cancellation, grace period, account hold, pause, expiry, revocation, refunds through voided purchases) to a Cloud Pub/Sub topic. FamilyOS receives them at `POST /api/billing/google-play/notifications` through a Pub/Sub **push** subscription with authentication enabled.

Processing rules:
- The request must carry a Google-signed OIDC token. FamilyOS validates the issuer (`accounts.google.com`), the audience set in `Billing:GooglePlay:Notifications:Audience`, and the verified `email` claim, which must equal `Billing:GooglePlay:Notifications:ServiceAccountEmail`. Until both settings are present, every request is rejected.
- The notification's `packageName` must match `Billing:GooglePlay:PackageName`.
- The notification type is only a hint. FamilyOS looks up the stored purchase by token hash and re-verifies it with the Android Publisher API (`ReconcilePurchaseAsync`). Access always follows Google's current state, so duplicate, replayed and out-of-order notifications converge on the same result. Revoked, expired, on-hold and paused subscriptions close access immediately instead of at the stored expiry. Renewals extend it. An older purchase never shortens access granted by a newer one.
- Responses: `204` acknowledges. Malformed messages, other packages, test notifications, one-time products and purchases the app hasn't claimed yet are acknowledged; the app's verify call reads live state when it claims the purchase. A `503` is returned when Google or billing configuration is unavailable, so Pub/Sub redelivers with backoff.
- Purchase tokens are never logged. Each notification logs only its kind, type, outcome and a fixed reason, and increments `familyos_google_play_notifications_total{kind,outcome}`.

Setup (operator):
1. Create a Pub/Sub topic and grant `google-play-developer-notifications@system.gserviceaccount.com` the Publisher role on it. In Play Console, go to Monetization setup, then Real-time developer notifications, and set the topic.
2. Create a dedicated service account for push authentication. Create a **push** subscription to `https://<api-host>/api/billing/google-play/notifications` with authentication enabled, using that service account and the same URL as the audience.
3. Set `GOOGLE_PLAY_RTDN_AUDIENCE` (the push URL) and `GOOGLE_PLAY_RTDN_PUSH_SERVICE_ACCOUNT` (the service account email) in the Portainer stack.
4. Use Play Console's "Send test notification" and confirm a `test_notification` outcome in the API logs.

## Required configuration before live purchases

- Google Play Console subscription product IDs, base-plan IDs and offer IDs for monthly and annual base plans for the single membership product.
- Membership trial offer configuration (30 days) and eligibility rules.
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

## Promotional offers, referral codes and marketing attribution (#175)

Promotional eligibility is a layer over the existing subscription catalogue and verified entitlement system; it is not a second subscription system.

- A **product/base plan** defines the single full-access FamilyOS membership and its monthly or annual billing cadence.
- An **offer** defines visibility and eligible commercial terms for that product: introductory pricing, discount, duration, eligibility and its Google Play offer mapping.
- A **referral code** grants access to a specific offer/campaign after server-side validation. Campaign-wide codes and unique partner/referrer codes are supported by the planned design.
- **Attribution** records the marketing source and referral touchpoints so verified subscription conversions and later billing lifecycle events can be measured by campaign/partner.

Public catalogue responses continue to show only public plans and explicitly public offers. Hidden offers must not be exposed by catalogue enumeration or guessed IDs; they are returned only after an authenticated, rate-limited server validation of a valid code. Code validation never creates an entitlement and never bypasses Play checkout or server purchase verification.

The server must validate campaign status, offer mapping, start/end times, redemption limits, account/household eligibility and applicable Play offer eligibility. The client displays only the server-approved offer. The final purchase must match the configured Google Play product/base plan/offer and verified purchase details; any mismatch fails closed. Google Play is authoritative for available billing mechanics, pricing and offer eligibility. Do not assume arbitrary recurring discounts or custom price overrides can be applied outside Play Console configuration.

Marketing attribution should survive the existing household-first onboarding and interrupted subscription setup. Record UTM-compatible source/medium/campaign/content/term, referral/campaign/partner identifiers and timestamps with documented first-touch/last-touch and attribution-window rules. Link conversion and renewal/cancellation/refund/revocation events only after the billing provider event or purchase is verified. Never store or log raw purchase tokens, service credentials or unnecessary personal data.

Planned reporting includes referral validations, household creation, offer selection, checkout starts, verified paid conversions, conversion rates, recurring revenue, refunds/cancellations and retention by channel/campaign/partner. Customer acquisition cost is meaningful only when campaign spend is entered. Distinguish observed clicks from inferred visits and do not report CAC without spend data.

Campaign administration must be restricted to authorized operators, audited, rate-limited and able to disable codes/offers immediately. Redemption caps must be concurrency-safe. Raw event retention and access controls must be defined before analytics launch.

Implementation is tracked in #175 and depends on the verified billing catalogue, purchase verification and entitlement lifecycle in #17. It will plug into the post-household subscription step in PR #174; it must not delay or weaken the current authentication/onboarding release gate. Keep existing public prices unchanged unless the owner explicitly approves a commercial change. Use Google Play license testers/test payment methods for testing; never create a $0.01 production subscription to avoid test charges.



The Debug-only demo provider never calls Google Play or grants a server entitlement and displays no simulated price. Release builds use the localized monthly and annual recurring prices returned by Google Play.



Membership trial eligibility is enforced at two layers: the catalog hides the configured membership trial offer after a verified trial has been used by the same FamilyOS user or household, and purchase verification rejects a new membership trial token for that user/household. Google Play independently enforces eligibility for the signed-in Play account.
