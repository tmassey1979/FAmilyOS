# Outcomes dashboard

`GET /api/outcomes` (Owner and Adult only, policy `AdultOrOwner`; Teens and children get 403)
returns household-wide metrics for the caller's own household. Nothing is broken down per member,
so the dashboard never reveals one member's activity beyond what adults can already see in Tasks,
Requests and Shopping. Calculation lives in `OutcomesCalculator`
(`src/FamilyOS.Application/Pulse/OutcomesQueries.cs`).

All windows are rolling and end at the moment of the request (UTC). The eight weekly buckets are
consecutive 7-day windows; the newest one covers exactly the same span as "last 7 days".
`weekStartsUtc` gives each bucket's start so the app can label it in local time.

| Field | Meaning | Source timestamp |
| --- | --- | --- |
| tasksCompletedLast7Days / Last30Days | Tasks currently Completed, by completion time | `TaskItem.CompletedAtUtc` |
| avgTaskCompletionMinutes | Mean tracked time of completed tasks (time segments, else the estimate); null when none | Task time segments |
| requestsApprovedLast7Days / Last30Days | Requests that reached fully Approved in the window, even if they later moved to execution or completion | Request history (first Approved entry) |
| requestsDeniedLast7Days / Last30Days | Requests denied in the window | Request history (Denied entry) |
| approvalRateLast7Days | approved ÷ (approved + denied) over 7 days, in percent; null with no decisions | Derived |
| shoppingItemsPurchasedLast7Days | Shopping items marked purchased | `ProcurementItem.PurchasedAtUtc` |
| openTasks | Tasks Created, Assigned, Reassigned, Accepted, InProgress or Paused | Current status |
| pendingRequests | Requests Submitted, UnderReview, WaitingForInformation or ConditionallyApproved | Current status |
| queuedShoppingItems | Shopping items Queued, Approved or InCart | Current status |
| weeklyTasksCompleted / weeklyRequestsApproved / weeklyShoppingPurchased | Eight weekly counts, oldest first | As above |

Editing a task, request or item later does not move it between windows. Before December 2026
the metrics used the row's last-updated time, which did; it also dropped approved requests once
they moved on to execution and left today's activity out of the weekly chart.

## App behaviour

- Empty household: a short explanation instead of a wall of zeros.
- Loading: status line "Loading household outcomes…"; pull to refresh or the Refresh button.
- Error or offline: the error is shown and the last figures stay on screen with the time they
  were loaded.
- Accessibility: each metric card and weekly bar has a spoken description
  (`OutcomesPresenter`), each series has a text summary, section titles are headings, and
  label columns size to their text so large font settings stay readable.

Tests: `OutcomesMetricsTests` (API fixtures, tenant isolation, Teen 403) and
`OutcomesPresenterTests` (labels, spoken text, empty state).
