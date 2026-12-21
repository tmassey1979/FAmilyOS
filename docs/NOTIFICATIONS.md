# Notifications

Every notification FamilyOS creates is an inbox row for one household member. After the row is
saved, `NotificationPushInterceptor` pushes it once to that member's registered devices. Handlers
must not push on their own: the interceptor is the only push path for inbox notifications, so the
recipient checks and quiet hours below apply to all of them
(`NotificationPushDeliveryTests` pins this).

Push is skipped when:

- the recipient is no longer an active member of the notification's household, or
- the recipient has quiet hours on and it is within them in the household time zone, unless the
  notification is a safety alert (`EmergencySos`, `CheckInRequested`, `CheckInResponded`). See
  `QuietHoursNotificationPolicy`. Equal start and end times mean quiet all day.

The inbox row is always kept, even when the push is held back. The in-app list of this matrix
lives in `src/FamilyOS.Maui/Services/NotificationCatalog.cs` and is shown under
"Who gets what" on the Notifications page; `NotificationCatalogTests` fails if a server
notification type is missing from it.

## Matrix

| Type | Trigger | Recipients | Quiet hours |
| --- | --- | --- | --- |
| TaskAssigned | Task created or reassigned with an assignee, recurring next occurrence, paused task resumed | The assignee, unless they did it themselves | Apply |
| TaskDeclined | Assignee declines a task | Task creator | Apply |
| Info | Child submits a chore for its reward | Every active Owner and Adult | Apply |
| Info | Adult approves a chore reward | The child | Apply |
| Info (or any type) | Manual `POST /api/notifications` | The specified active member of the same household | Apply unless safety type |
| RequestReceived | Request submitted to a named recipient | That recipient | Apply |
| RequestSubmitted | Request submitted | Every active Owner and Adult except the requester | Apply |
| RequestQuestionAsked | Approver asks a question | Requester | Apply |
| RequestApproved / RequestDenied | Approve or deny, including owner policy override | Requester | Apply |
| CalendarReminder | Execution plan commit or met condition adds a calendar event | Requester, unless they acted themselves | Apply |
| ProcurementChanged | Execution plan commit or met condition adds shopping items | Requester, unless they acted themselves | Apply |
| ConditionPending | Reserved, not created today | None | Apply |
| LocationArrived / LocationDeparted | Sharer enters or leaves a saved place | Members granted location viewing by that sharer | Apply |
| EmergencySos | Member presses SOS | Every other active member | Bypass |
| CheckInRequested | Member asks another to check in | The target member | Bypass |
| CheckInResponded | Target answers a check-in | The member who asked | Bypass |

`POST /api/notifications/test` sends a test push straight to the caller's own devices and creates
no inbox row.

## Changing this

When you add a notification, add a row here and an entry in `NotificationCatalog`, and create it
with `Notification.Create` plus `SaveChangesAsync`. Do not call `IPushNotificationSender` directly.

## Tapping a notification (#128)

Every push carries `notificationId`, `notificationType` and, when there is one, `relatedEntityType` and `relatedEntityId`. It never carries a route.

The app maps `relatedEntityType` to a page with a fixed allowlist (`NotificationDeepLink.EntityRoutes`):

| Related entity | Opens |
|---|---|
| Task | Tasks |
| Request | Requests |
| Calendar | Calendar |
| Procurement | Shopping |
| CheckInRequest | Check-ins |
| SavedPlace, EmergencySos | Map |
| anything else | Notifications inbox |

- A tap that arrives before sign-in is restored (cold start) or while the app is locked waits until the household Shell is showing (`NotificationTapQueue`).
- Before opening, the app marks the notification read. If the server says it is not the member's notification (404/403), the inbox opens instead. The destination page loads through the API, which checks authorization again.
- Each notification opens at most once per session. Signing out drops any pending tap.
- Inbox rows with a destination get an **Open** button that uses the same mapping.
- A test fails if the API starts emitting a related entity type that has no destination.

Firebase registrations are retired when FCM reports `Unregistered` or `SenderIdMismatch`.
