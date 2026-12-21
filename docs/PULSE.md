# Family Pulse (Home dashboard)

Source: `GET api/pulse` → `PulseQueryHandler` (`src/FamilyOS.Application/Pulse/PulseQueries.cs`), rendered by `src/FamilyOS.Maui/Pages/HomePage.cs`. Every number comes from this response. The client never fills in demo or placeholder values. Child and Teen members are routed to My Space (`//youth`) before Pulse loads.

## Metric and source mapping

| Dashboard item | Source | Owner / Adult | Teen / Child |
|---|---|---|---|
| Next up | Oldest Submitted/UnderReview request, then the earliest-due open task (the task wins when both exist) | Any household task or request | Only tasks assigned to them |
| Awaiting approval | Requests in Submitted or UnderReview | Household count | Always 0 |
| Due today | Open tasks with a due time inside the **household's local day** (`HouseholdDayWindow`, family time zone, DST-aware) | All household tasks | Only tasks assigned to them |
| Need acceptance | Tasks in Assigned status assigned to the viewer | Their own | Their own |
| Coming up | Calendar events and open tasks due in the next 48 hours (max 10) | All | Events plus their own tasks |
| Shopping summary | Items Queued, Approved (legacy) or InCart; primary store = the store most of those items prefer, or none | Shown | Hidden |
| Waiting / blockers | Their requests waiting for info, pending conditions, their overdue tasks, conditionally approved requests | Household conditions and requests | Only their own requests and tasks |
| Birthday greeting | Member date of birth on the household's local date | Own | Own |

Tests: `PulseDashboardTests` (API, role visibility, local day, store, empty household), `HouseholdDayWindowTests` (domain), `PulseDashboardStatusTests` (client states).

## States

`PulseDashboardStatus` decides what Home shows after each load:

| State | When | Shows |
|---|---|---|
| Ready | Pulse loaded with activity | Dashboard, no banner |
| Empty | Pulse loaded with nothing to do (new household) | Dashboard with zero counts and "Nothing needs you yet…" guidance |
| Stale | Refresh failed after an earlier success | Earlier data with "Couldn't refresh. Showing what we had N min ago." |
| Offline | Network failure | Earlier data with an offline note, or a cleared dashboard and "You're offline…" if nothing loaded yet |
| Failed | Other failure with no earlier data | Cleared dashboard and the safe error message |

If household members fail to load, the members row says so instead of looking like an empty household. Pull-to-refresh uses `FoRefreshView`, which always stops the spinner. Before this change the spinner on every page kept spinning after a pull.

## Not provided by the API

There is no household activity timeline (who did what, when) in the Pulse contract. The dashboard does not infer one from other feeds. Adding it needs a new API contract first.
