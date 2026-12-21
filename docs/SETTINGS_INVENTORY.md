# Settings inventory

Owner for this inventory: FamilyOS mobile + API maintainers. Update this file whenever a setting is added, removed, or its persistence/authorization contract changes.

Status definitions:
- **Implemented** — UI and persistence/behavior are present in the current MAUI/API implementation.
- **Partial** — a related screen or underlying capability exists, but the complete settings workflow or verification is missing.
- **Planned** — no complete user-facing setting exists yet; do not render a control that implies it works.

## Account and profile

| Setting / information | Current location | Persistence / source of truth | Owner | Status | Remaining work |
|---|---|---|---|---|---|
| Display name | Settings → My profile | `api/me/profile` | MAUI + API | Implemented | Verify validation and refresh after update on device |
| Profile picture | Settings → My profile | `api/me/avatar` | MAUI + API | Implemented | Verify camera/library permission and crop flow on device |
| Account role and member ID | Settings → Account & household | Authenticated `api/me` response | API | Implemented (read-only) | None identified |
| Household name and active-member count | Settings → Account & household | Family API | API | Implemented (read-only) | None identified |
| Sign-in credentials / password / MFA | Keycloak account flows | Keycloak | Identity platform | Partial (outside Settings) | Document account-management route and verify recovery/MFA flows; do not duplicate credentials in the app |
| Biometric unlock | Not exposed | No app-level credential store contract | MAUI + platform security | Planned | Requires platform-backed secure storage, fallback, lockout and threat-model tests before exposure |

## Appearance

| Setting | Current location | Persistence / source of truth | Owner | Status | Remaining work |
|---|---|---|---|---|---|
| System / Light / Dark theme | Settings → Appearance | Device-local theme preference via `IThemeService` | MAUI | Implemented | Verify all core screens update at runtime in all three modes on Android |

## Notifications

| Setting | Current location | Persistence / source of truth | Owner | Status | Remaining work |
|---|---|---|---|---|---|
| Quiet-hours enabled | Settings → Quiet hours | `GET/PUT api/me/quiet-hours` | MAUI + API | Implemented | Push suppression is enforced server-side; in-app inbox entries remain available |
| Quiet-hours start/end | Settings → Quiet hours | Server stores minute-of-day values; push evaluation uses the household timezone | MAUI + API | Implemented | Validate daylight-saving boundary behavior in deployment and device acceptance |
| Notification catalog (who gets what) | Notifications page, "Who gets what" | `NotificationCatalog` mirrors docs/NOTIFICATIONS.md | MAUI | Implemented | Keep in step with server notification types (test enforced) |
| Per-category notification preferences | Not exposed | No general preference contract confirmed | API + MAUI | Planned | Define categories, defaults, server enforcement and migration before adding controls |
| Push permission and device registration | Notification/platform flows | OS permission + push registration service | MAUI + API | Partial | Verify token lifecycle, permission denial/recovery, delivery receipts and tap routing on physical devices |

## Location and privacy

| Setting | Current location | Persistence / source of truth | Owner | Status | Remaining work |
|---|---|---|---|---|---|
| Household location sharing consent | Location settings | Location consent API | MAUI + API | Implemented | Verify persisted state and error recovery on device |
| Per-member location viewer grants | Location settings | Viewer-grant API | MAUI + API | Implemented | Verify grant changes reconcile from server and display the confirmed member state |
| Location history consent | Location settings | Location history consent API | MAUI + API | Implemented | Verify retention and deletion behavior |
| Battery-status sharing consent | Location settings | Battery consent API | MAUI + API | Implemented | Verify status visibility follows viewer grants |
| Continuous tracking start/stop | Location settings | Android foreground service + consent state | MAUI + Android | Partial | Verify lifecycle, reboot/permission behavior, battery policy and user-visible notification |
| Location update interval / accuracy controls | Not exposed | No supported user preference contract confirmed | MAUI + API | Planned | Define safe server/device policy before exposing sliders |

## Integrations and modules

| Setting | Current location | Persistence / source of truth | Owner | Status | Remaining work |
|---|---|---|---|---|---|
| Google Calendar connection status | Settings → Google Calendar | Google Calendar integration API | API | Implemented | Verify OAuth return, cancellation and reconnect on device |
| Google Calendar connect / sync / disconnect | Settings → Google Calendar | Google OAuth and integration API | MAUI + API | Implemented | Verify failure states and duplicate-safe sync |
| Optional module enablement | Not exposed | Subscription/module entitlement contract | Product + API + MAUI | Planned | Define entitlement source of truth and module lifecycle before controls |
| Subscription / plan management | Onboarding / billing flow | Current purchase integration | Product + API + MAUI | Partial | Complete real purchase verification, restore and entitlement reconciliation before launch |

## Data, diagnostics and destructive actions

| Setting / action | Current location | Persistence / source of truth | Owner | Status | Remaining work |
|---|---|---|---|---|---|
| Export personal/family data | Not exposed | No export workflow confirmed | API + MAUI | Planned | Define portable export format, authorization and audit behavior |
| Delete household data | Debug-only Settings card; owner only | Family reset API, gated by `FamilyResetPolicy` (404 in Production; Development on by default; Testing/Staging need `Family:Reset:Enabled=true`) | API + MAUI | Implemented (debug only) | Keep excluded from Release builds and retain typed + explicit confirmation |
| Sign out | App account/navigation flow, not reset | Auth session / Keycloak | MAUI + identity platform | Implemented | Keep visually distinct from household deletion |
| User-facing diagnostics | Startup diagnostics page | Local diagnostics | MAUI | Partial | Decide which safe diagnostics belong in Settings; preserve useful developer diagnostics during pre-launch work |

## Release guardrails

- Never render a toggle, slider, or action unless it has a real source of truth and a defined failure/reconciliation state.
- Server-backed controls must display the server-confirmed value after writes; an ambiguous write must be reconciled by reading the server or remain visibly unverified.
- Destructive household actions must remain absent from Release builds and must never be confused with sign-out.
- Do not add biometric unlock until its platform security and fallback requirements are implemented and tested.
- Device validation is still required for theme runtime updates, quiet-hours daylight-saving boundaries, OAuth return/reconnect, push lifecycle and location consent/tracking.
