# Offline mutation policy

**Status:** implementation-backed policy for the current mobile client allowlist. This is not a promise that every FamilyOS feature works offline.

## Safety rules

- Only mutations explicitly accepted by `OfflineMutationPolicy.CanQueue` may be persisted for replay.
- Only same-origin API requests with JSON content are eligible. Unsupported methods, paths, content types, and external origins are sent normally and are never queued.
- Current eligible operations are replacement-style `PUT` updates to household details, the signed-in member's profile and quiet-hours settings, a task, a task's planned times, a request, or a member role; and `DELETE` of a task.
- State-transition `POST` operations (including task completion), invitations, finance transactions, Google Calendar connection changes, uploads, and all unlisted routes are not queued.
- Queue data is encrypted at rest using a key held by platform secure storage and is partitioned by authenticated user + confirmed household. Scope is established only after server-confirmed household context.
- Queue capacity is 100 pending mutations per user/household. At capacity, a new mutation is rejected with an explicit `OfflineQueueFullException`; existing work is not evicted.
- Queue entries retain a stable mutation ID / idempotency key. Replay requires current authentication and server authorization. FIFO order is strict: a blocked, failed, or not-yet-due earlier mutation prevents later mutations from overtaking it.
- Transient transport errors, HTTP 408, 429, and 5xx responses are retained with persisted exponential backoff (30 seconds initially, capped at one hour).
- HTTP 2xx removes a mutation. A DELETE returning 404 is treated as already complete. Other 4xx responses, including 401, 403, 404 for PUT, and 409, are retained and marked as requiring user action; they are not automatically retried.
- The Pending Changes screen exposes retry and confirmed discard. Retry preserves the original ID and payload. The UI must not display queued request bodies because they can contain private household data.
- Clearing the active scope on sign-out does not delete the encrypted queue. Re-authenticating into the same user + household restores that queue; another user or household cannot read or replay it.

## Route allowlist

| Method | Route | Offline behavior |
|---|---|---|
| PUT | `/api/family` | Queue household replacement/update |
| PUT | `/api/me/profile` | Queue own profile update |
| PUT | `/api/me/quiet-hours` | Queue own quiet-hours update |
| PUT / DELETE | `/api/tasks/{taskId}` | Queue task update or delete |
| PUT | `/api/tasks/{taskId}/planned-times` | Queue planned-time replacement |
| PUT | `/api/requests/{requestId}` | Queue request update |
| PUT | `/api/family/members/{memberId}/role` | Queue role update; server authorization is rechecked at replay |

The allowlist is intentionally conservative. Add a route only after confirming replacement/idempotent semantics, server-side idempotency coverage, current authorization checks, and regression tests for duplicate replay and cross-household isolation.

## Known limitations / release acceptance

- A 409 conflict is preserved but is not automatically merged. The user must resolve the server-side record before retrying or discard the stale queued mutation.
- The current screen provides retry/discard, not an in-app payload editor or field-level conflict resolver.
- Automated store-recreation tests cover persistence across a new store instance using retained preferences and secure key storage. Physical process-kill, OS eviction, app-upgrade, airplane-mode, token-expiry, and two-device conflict acceptance are still required.
- Account/household scope isolation is covered by automated tests; physical account-switch and sign-out acceptance remain required.
- External side effects must use an outbox or equivalent transactional publication mechanism; database idempotency alone cannot guarantee exactly-once behavior for an external system.

## Required tests when changing this policy

- Positive and negative route/method/content-type/origin allowlist cases.
- Capacity boundary and proof that full queues preserve existing mutations.
- Encrypted persistence, process recreation, user/household isolation, and sign-out scope behavior.
- Duplicate idempotency replay, changed-payload key reuse, concurrent duplicate requests, and cross-user key isolation.
- 2xx, DELETE 404, permanent 4xx, 408, 429, and 5xx response classification.
- FIFO blocking, retry deadlines/backoff, account changes during in-flight requests, and authorization changes before replay.

## Replay horizon and server retention

- The MAUI client replays a queued mutation automatically only while it is at most
  **7 days** old (`OfflineReplayHorizon.MaxReplayAge`). Older entries are never sent
  automatically, and **Retry** cannot send them either. They stay on the Pending Changes
  screen, marked "Too old to sync safely", until the member discards them and makes the
  change again.
- The API keeps `familyos."OfflineIdempotencyRecords"` for **8 days**
  (`OfflineIdempotencyRetention.RetentionPeriod` = client horizon + 1 day for clock skew).
  This guarantees that any replay the client still sends automatically matches its stored
  record and is answered as a duplicate rather than applied as a new operation.
- `OfflineIdempotencyRetentionWorker` purges expired records 45 seconds after startup and
  then hourly, deleting 500 rows per statement (one short transaction per batch) using the
  `IX_OfflineIdempotencyRecords_CreatedAtUtc` index. If a run fails, it retries after
  5 minutes; the next run resumes from whatever is still expired.
- Changing either value requires changing both together; the server retention must stay
  longer than the client horizon.
