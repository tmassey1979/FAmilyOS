# Calendar time handling and API capabilities

## Household time
- Events are stored in UTC (`StartUtc`, `EndUtc`).
- The MAUI calendar renders, groups and edits events in the **household time zone** (`Family.TimeZone`, an IANA id), not the phone's zone. If the household zone is missing or unknown, the device zone is used. When the two differ, the page subtitle says which zone times are shown in.
- Day ranges are household-local midnights converted to UTC (`HouseholdCalendarClock.RangeUtc`), so a DST day is 23 or 25 hours long.
- Wall-clock times entered in a spring-forward gap (e.g. 2:30 AM on DST start) move forward by the gap; ambiguous fall-back times use the first (daylight) occurrence.

## All-day events
- Stored as household-local midnight to the next household-local midnight (exclusive end), the same convention the birthday synchronizer uses.
- Multi-day all-day events cover `[start, end)` and show on each visible day.
- Editing an all-day event keeps its number of days and re-anchors to local midnights.

## Range query contract
`GET api/calendar?from=&to=` returns non-cancelled events overlapping the half-open range `[from, to)`:
- events with an end overlap when `start < to && end > from`;
- events with no end (or end <= start) are points in time and appear only when `from <= start < to`;
- `to` must be after `from` and the range at most 400 days, otherwise 400 Bad Request.

## Capabilities not in the API yet (backend dependency)
| Capability | Status |
| --- | --- |
| Attendees | No attendee model, endpoint or DTO exists. Needs a domain entity (event to member), create/update API and a sync mapping for Google attendees before the client can expose it. |
| Edit linked request/task or description | `PUT api/calendar/{id}` accepts title, start, end, all-day and location only. Links and description are set at create time; changing them needs the update contract extended. |
| Recurring events | Not modelled for calendar events (task routines are separate). |

Google Calendar connect, sync and disconnect still need physical-device acceptance (see #36).
