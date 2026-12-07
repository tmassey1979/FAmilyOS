# Authentication, onboarding and billing acceptance

This checklist is the manual/device acceptance companion to PR #174 and GitHub issues #126 and #17. Automated CI is necessary but does not replace Keycloak, Android lifecycle or Google Play sandbox verification.

## Keycloak account lifecycle
- [ ] Fresh install: register with a new email address.
- [ ] Verification email arrives from the configured sender; the link completes verification and returns the user to a usable sign-in flow.
- [ ] Unverified accounts cannot enter authenticated FamilyOS routes.
- [ ] Password reset email arrives and the reset link completes successfully.
- [ ] Password-only sign-in succeeds when TOTP has not been enrolled.
- [ ] User can explicitly enroll TOTP and then sign in with it.
- [ ] User who has not enrolled TOTP is never forced into an OTP setup action.
- [ ] Browser sign-in cancellation, malformed callback, state mismatch and expired callback fail safely.
- [ ] Expired/revoked refresh tokens route to sign-in without exposing cached household content.

## Device unlock and session privacy
Test on a physical Android device with a secure screen lock configured.
- [ ] Fresh authenticated app launch displays the device authentication gate before Shell or cached family/finance data is visible.
- [ ] Biometric success unlocks the existing authenticated session.
- [ ] Device PIN/password/pattern fallback succeeds when biometrics are unavailable or declined.
- [ ] Cancelled or failed device authentication leaves the app locked and offers retry.
- [ ] Sending FamilyOS to the background and returning requires device authentication again.
- [ ] Process kill/restart requires device authentication before protected content is shown.
- [ ] Choosing Sign out clears local credentials and scoped offline state before onboarding appears.
- [ ] Sign out resets household-creation progress, selected add-ons and any Debug-only test plan; a different account must never inherit the previous account's local test selection.
- [ ] If local sign-out fails, the screen offers only Retry sign out; background/resume and process kill/restart must not restore an unlock path while sign-out remains required.

Biometrics are a local operating-system privacy gate, not server authentication. No biometric material is stored by FamilyOS.

## Non-Development billing release gate
Until verified Google Play entitlements are implemented, run these against a non-Development deployment:
- [ ] Authenticated `GET /api/me` returns the user's identity but withholds `FamilyId`, `MemberId` and `Role`.
- [ ] MAUI routes to onboarding rather than restoring the household Shell.
- [ ] Previously cached household and finance data are not exposed after a gated startup.
- [ ] `GET /api/me` reports only `HasHousehold` and `HasCoreEntitlement` flags while withholding household/member identifiers.
- [ ] If the app is killed after household creation but before purchase, the next launch resumes the subscription screen instead of offering duplicate household creation.
- [ ] Authenticated `POST /api/family` creates the household shell before subscription signup.
- [ ] After household creation, onboarding presents subscription selection; no paid feature is unlocked by household creation alone.
- [ ] All other `/api/*` requests return HTTP 503 with code `billing_not_configured`.
- [ ] Realtime `/hubs/*` and `/avatars/*` return HTTP 503 with code `billing_not_configured`.
- [ ] `/health` and `/health/ready` remain available for deployment health checks.
- [ ] Development retains local workflows for integration testing.

## Google Play sandbox — blocked on Play Console setup
Do not attempt to mark these complete until exact product/base-plan/offer IDs, package name and least-privilege Developer API access have been supplied and validated.
- [ ] Core monthly and annual purchase and 30-day trial eligibility.
- [ ] Location, Finance and combined bundle add-on purchase.
- [ ] Pending purchase remains unentitled until Google reports payment complete.
- [ ] Server verifies every token using `purchases.subscriptionsv2.get` before granting access.
- [ ] Purchase acknowledgement, duplicate/replay rejection and wrong-account/household binding.
- [ ] Restore after reinstall and account/device changes.
- [ ] Renewal, cancellation, grace period, billing retry, account hold, expiry, refund/revocation and plan change.
- [ ] RTDN delivery is authenticated, idempotent and followed by a fresh Developer API lookup.
- [ ] No purchase tokens or service-account credentials appear in logs, client binaries or source control.

## Evidence
Record app version/build, Android version/device model, deployment environment, sanitized test result and relevant CI run. Never attach access tokens, refresh tokens, verification links, purchase tokens, service-account keys or family/financial personal data.