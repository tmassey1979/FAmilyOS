# FamilyOS authorization matrix

**Status:** implementation-backed baseline; not a P0 sign-off. This document records the roles and enforcement that exist today and calls out the remaining acceptance gaps.

## Identity and tenant boundary

A family request is authorized only when the authenticated identity resolves to a user whose FamilyId and FamilyMemberId point to the same active FamilyMember row. A missing, inactive, soft-deleted, or cross-family membership does not receive family context.

Application handlers must scope resource queries by the resolved FamilyId; resource IDs are never treated as authorization. Where an operation targets another member, the target must also be an active member of that same family.

## Implemented roles

The domain currently defines **Owner**, **Adult**, **Teen**, and **Child**. **Caregiver** and **Guest are not implemented roles**: they cannot be assigned or invited, and must not be represented in UI as supported until their permissions are designed and tested.

| Role | FamilyMember policy | AdultOrOwner policy | OwnerOnly policy |
|---|---:|---:|---:|
| Owner | Allow | Allow | Allow |
| Adult | Allow | Allow | Deny |
| Teen | Allow | Deny | Deny |
| Child | Allow | Deny | Deny |
| Caregiver | Unsupported | Unsupported | Unsupported |
| Guest | Unsupported | Unsupported | Unsupported |

The policies are a baseline, not a substitute for resource-specific authorization. Handlers must continue to enforce ownership, assignment, consent, and member visibility.

## Resource-specific enforcement

| Area | Implemented boundary |
|---|---|
| Household and members | Active members can read household/member summaries. Owner or Adult can add members. Only Owner can change roles, deactivate members, or reset the household. Member display-name changes are restricted to the member or an authorized household administrator. |
| Invitations | Owner or Adult can create, list, and revoke invites. Acceptance requires authentication. Revocation, expiry, and prior acceptance are checked server-side. An invite cannot move an account already linked to another household. |
| Tasks and calendar | Queries and mutations are scoped to the active household; item IDs alone do not grant access. Calendar event creation validates both linked task and linked request references against the active household. Recurring task generation revalidates default assignees against active household membership. |
| Requests and approvals | Request, history, policy, and queue access is scoped to the active household; mutations verify the request's household and the actor's permitted action. |
| Finance | Envelopes and ledger entries are household-scoped. Teen and Child visibility is limited to shared envelopes and their own assigned envelopes; management of household finance and physical accounts is restricted to Owner/Adult. |
| Procurement and shopping | Items and carts are household-scoped; a member cannot hold or mutate another household's item/cart. |
| Meals and recipes | Meal plans and entries are household-scoped. Entry removal validates both the entry and its parent plan against the active household. A meal cannot be assigned a recipe from another household; ingredient expansion only loads household-owned or shared catalog recipes. |
| Chat | Hub connections join member-specific groups. Fan-out is limited to active members whose user-to-family/member association still matches the household. Message history and sender profiles are household-scoped. |
| Notifications and devices | Notifications are filtered by both household and recipient member. Mark-read operations require the current recipient. Device registrations are revoked when a member is deactivated. |
| Location and check-ins | Location sharing requires explicit consent and viewer grants to active members of the same household. History/trips require consent and a matching grant. Check-ins validate both requester and target membership in the same household. |

## Regression coverage

The database-backed API suite includes negative cross-household tests for tasks, calendar (including linked request references), recurring task assignees, finance, procurement (including inconsistent cross-household cart references), requests, meals/recipes (including parent-plan tenant consistency), notifications, invitations, check-ins, and location sharing. It also covers role changes, invite revocation, member deactivation, chat authorization, and device-token revocation.

## Remaining P0 gaps

- Add the product-approved permission definitions for Caregiver and Guest before adding either role.
- Expand negative tests to every remaining resource, bulk/search/deep-link path, and background job; add explicit offline-replay tests after account/role changes.
- Add an end-to-end SignalR test proving that a revoked/deactivated or reassigned member stops receiving broadcasts on an already-open connection.
- Verify child/private profile fields and sensitive settings through a full endpoint-by-endpoint review.
- Verify subscription entitlements independently from role and consent checks.
- Complete privileged-access audit coverage without recording sensitive request payloads.

Do not close the tenant-isolation P0 issue until these gaps are resolved and the release CI executes the real database/API test suite.
