# Navigation and route inventory

`src/FamilyOS.Maui/Services/FeatureCatalog.cs` is the single list of where every screen is
reached from. `FeatureCatalogTests` checks it against `AppShell.xaml`, `AppShell.xaml.cs` and every
page class, so an orphaned page, a launcher entry that points nowhere or a route registered
without an entry point fails the build.

## Shell tabs (`//route`)

| Route | Page | Visible to |
| --- | --- | --- |
| home | HomePage | Adults (hidden for youth roles) |
| family | FamilyPage | Adults |
| youth | YouthExperiencePage ("My Space") | Everyone |
| finance | BudgetPage | Adults |
| map | FamilyMapPage | Adults |

Tab visibility comes from the server-confirmed role (`YouthRolePolicy`); the server still
authorizes every API call.

## Home launcher

The Home screen shows five categories, and "All features" lists every launcher entry. Each
feature is in exactly one category:

| Category | Features |
| --- | --- |
| Daily life | Tasks, Requests, Calendar, Budget |
| Family | Family, Chat, Check-ins, Outcomes |
| Home & meals | Meals, Recipes, Ingredients, Shopping |
| Places | Map, Location, Saved Places |
| Alerts & settings | Notifications, Emergency SOS, Settings |

Home "next action" cards open Tasks, Requests, Calendar or Meals (`FeatureCatalog.NextActionRoute`).
They used to target `//tasks`, `//requests` and `//calendar`, which are not Shell tabs, so tapping
them did nothing.

## Contextual routes

| Route | Reached from |
| --- | --- |
| OnboardingPage | Startup and sign-out; Settings and Family when creating or joining a household |
| PendingChangesPage | Settings → Offline changes |
| MyMoneyPage | My Space (youth) → My money |

Pushed pages (not Shell routes): Budget → Accounts, Envelopes, Bills; Recipe editor; Shopping
preview; Avatar crop; App unlock.

## Developer tools (Debug builds only)

Startup diagnostics, Design system gallery and Access token are registered inside `#if DEBUG`
and listed under Settings → Developer tools only in Debug builds. Release builds cannot route to
them.

## Removed

- `MorePage` and `FeaturePlaceholderPage`: an unused "More" placeholder whose Family map link
  pointed at an unregistered route. No More tab is planned.
- `HomeModuleCatalog`: an unused second launcher list that had drifted from the real one.
- `LoginPage`: an unused manual-token sign-in placeholder; sign-in is Keycloak via onboarding.

## Deep links

Android handles only `familyos://invite/...` (captured by `PendingInviteLinkService` and passed to
onboarding). No other deep links are registered, and no optional module is shipped as a
placeholder screen.
