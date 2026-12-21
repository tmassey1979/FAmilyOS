# Age-appropriate experience guidelines

FamilyOS is one coherent product with three intentionally different experiences. Age-appropriate design is expressed through information hierarchy, language, autonomy, visual tone and permissions—not by changing the brand or treating a younger member as a smaller adult.

## Toddler experience (ages 1–5)

**Design goal:** Help a very young child follow familiar routines with pictures, repetition and caregiver support.

- Keep the existing server-authoritative `Child` role and permissions; the toddler band changes presentation only.
- Use large picture-led routine cards for bedtime, brushing teeth, potty tries and other caregiver-configured activities.
- Offer preset choices only. Do not expose free-form task or request title/description entry to toddler members.
- Keep each screen short, vertically scrollable and usable with large touch targets; avoid dense dashboards, small tabs and long instructions.
- Use positive, neutral encouragement. Potty learning is never scored negatively, and missed attempts do not remove rewards or progress.
- Let a parent or guardian configure routines, timing, pictures and rewards. Do not imply a local-only checklist is saved or shared.
- Keep the baby-dragon helper, but let the routine pictures—not the mascot—carry the meaning.

## Child experience

**Design goal:** Help a child understand what they can do next and feel capable doing it.

- Use warm, encouraging, concrete language and short sentences.
- Lead with today's most useful information and a small number of obvious actions.
- Prefer large, visual, recognizable cues and vertically stacked action cards over dense dashboards.
- Keep primary choices focused on chores and requests; show personal money as a read-only summary until a member-scoped money detail screen exists. Place secondary destinations such as meals, goals and calendar lower in the hierarchy.
- Never style a read-only summary as an action or render a card that appears tappable without a working destination.
- Use a friendly, rounded baby-dragon character as the consistent Child-space mascot: oversized expressive eyes, a warm smile, soft green/teal shapes, a light belly and small rounded wings. Avoid fierce expressions, sharp/angular silhouettes, dark tribal or tattoo-like styling, and intimidating details. Pair the mascot with simple vector illustrations for child actions; artwork reinforces clear text labels and never replaces them. Keep all mascot artwork out of Teen and Adult dashboards.
- Keep decorative artwork out of teen and adult dashboards so each age experience has its own visual maturity.
- Use readable body text (14sp minimum for normal supporting copy) and touch targets at least 52dp high.
- Explain money in simple terms. Show only data the signed-in child is allowed to see; money views remain read-only unless a separately authorized workflow exists.
- Never expose adult household administration, approval queues, bulk actions or private information belonging to another member.
- Keep account settings personal: allow profile, appearance, notification preferences and sign-out; do not show technical member identifiers or adult-managed external integrations such as Google Calendar.

## Teen experience

**Design goal:** Support growing independence, planning and accountability without making the interface feel childish.

- Use direct, respectful language and a restrained visual style consistent with the FamilyOS brand.
- Lead with a compact personal overview: budget/savings, responsibilities, requests and calendar.
- Only show a dashboard shortcut when its destination is implemented and authorized; keep personal money as a summary until a member-scoped detail view is available.
- Use structured cards, clear status, due dates and activity history; avoid childish rewards language or oversized decorative elements.
- Put secondary destinations such as meals and goals behind a lower-priority section rather than giving every feature equal weight.
- Make personal money, planning and responsibility information easy to inspect, while preserving server-enforced privacy and read-only boundaries where appropriate.
- Use readable body text (14sp minimum for normal supporting copy) and touch targets at least 52dp high.
- Do not expose adult household administration, family approval queues or another member's private data.

## Adult and guardian experience

**Design goal:** Give adults complete household oversight without confusing management responsibilities with a youth member's private space.

- Preserve the full adult FamilyOS navigation and management capabilities permitted by the account's server-authorized role and entitlements.
- Keep household-level status, planning, finance, member management and approvals in adult destinations.
- Provide clear guardian entry points for managing youth responsibilities, permissions and family settings.
- Show youth member summaries only to authorized adults; do not silently impersonate a child or teen or present their private dashboard as the guardian's own view.
- Keep adult screens consistent with the shared FamilyOS design system: semantic theme tokens, shared components, clear hierarchy, accessible controls and light/dark theme support.

## Screen-by-screen role intent

A shared route or data source does not mean every role should receive the same screen. Each destination should use the member's role to decide its purpose, information hierarchy, actions and language.

| Screen | Child | Teen | Adult / Guardian |
|---|---|---|---|
| Home / My Space | Today's chores, simple wins, allowance snapshot and ask-for-help entry | Responsibilities, personal plans, budget/savings and requests needing attention | Household pulse, member overview, planning and management shortcuts |
| Tasks | Chores assigned to the child; accept/start/complete only their own work; no assign/manage controls | Responsibilities assigned to them plus tasks they created; clear ownership and due dates | Assigned to me, created by me and household tasks; assign/reassign and manage |
| Requests | My outgoing requests and their status; incoming requests only when explicitly addressed to the child | Outgoing and explicitly addressed incoming requests; own responses and status | My outgoing, incoming to me and family review as distinct workflows |
| Money | Simple personal allowance/balance and permitted activity; read-only | Personal budget, savings goals and permitted transactions; no household account administration | Household finance, allowances and authorized member-level management |
| Calendar | Child-visible events and simple upcoming schedule | Personal commitments plus family events they are allowed to see | Household calendar, event creation and member scheduling |
| Meals | See meals, nominate ideas and participate in age-appropriate choices | Contribute ideas, view plans and help coordinate | Full meal planning, recipe and household coordination |
| Family | A friendly view of their own family and approved contacts; no member administration | Family roster and permitted contact details; no role or access management | Member lifecycle, invitations, permissions and household settings |
| Map / Places | Only location information shared with them and permitted by guardian policy | Shared places and location features according to consent | Authorized household location and place management |
| Chat | Safe family conversations and age-appropriate contact list | Family communication with clear privacy expectations | Household communication and moderation controls |
| Settings | Basic profile, theme and age-appropriate preferences | Profile, privacy explanations and personal preferences | Account, household, module, subscription and administrative settings |

If a destination is not appropriate for a role, hide it from navigation and deep links must still be rejected by the server where the operation is unauthorized. Do not show a disabled adult screen as a substitute for a useful youth experience.

## Ownership and workflow semantics

Tasks and requests must communicate ownership explicitly rather than relying on one ambiguous "Assigned" label.

- **Created by** identifies the member who initiated the item.
- **Assigned to** identifies the member responsible for completing a task.
- **Requested by** identifies the requester.
- **Sent to** identifies the intended recipient when a request is addressed to a member.
- **Reviewing / Assigned reviewer** identifies the adult or guardian responsible for approval.
- **Completed by** identifies the member who completed the work and belongs in history/audit details.

Active task views are separated into assigned-to-me, created-by-me, and (for authorized adults) household work. Completed, cancelled, skipped, and declined tasks leave active lists and remain available in History.

Active request views show outgoing requests separately from incoming requests and adult family review. Completed, denied, and withdrawn requests leave active lists and remain available in History. A household-wide approval queue is not a substitute for a personal incoming inbox; direct recipient support must be represented in the domain and authorized by the API before a UI presents a request as addressed to a member.

Requests carry three separate identities: **Created by** (requester), **Sent to** (optional recipient, `RecipientMemberId`) and **Assigned reviewer** (`CurrentApproverMemberId`). `GET /api/requests/mine` returns active outgoing requests, `GET /api/requests/incoming` returns active submitted requests addressed to the signed-in member, and `GET /api/requests/approval-queue` (Owner/Adult only) never includes the reviewer's own requests. Child screens say "My asks / Asks for me" and do not name the reviewer; Teen screens say "Outgoing / Incoming"; adult screens say "My requests / Incoming to me / Family review".

Child, Teen, and Adult screens use age-appropriate labels for these same underlying ownership facts. UI filtering is for clarity only; the API remains the security and authorization boundary.

## Shared requirements

- Use the shared `Fo*` controls and semantic theme resources. Do not introduce hard-coded colors in page code.
- Respect the Brightside design tokens, rounded typography, spacing, card and button styles.
- All interactive controls must have an accessible name and hint where the action or state is not self-evident.
- Keep important copy readable and controls comfortably tappable; do not rely on color or emoji alone to communicate meaning.
- Preserve WCAG AA contrast, dynamic type and reduced-motion behavior.
- Empty, loading, offline and failed states must remain distinct. A failed request must never look like an empty or completed state.
- Server authorization is the security boundary. Role-aware navigation and hidden controls are presentation only.

## Role and age transitions

- Use the server-authoritative family role to select the current experience.
- Do not infer or silently change a member's role from local device state or an unverified date of birth.
- DOB collection, guardian-approved age transitions and any resulting role change belong to the dedicated age-transition workflow in issue #180.
- Until that workflow exists, the UI must not imply that age-based role transitions or compensation settings are already available.

## Review checklist

Before an age-specific screen is accepted, verify:

- [ ] The screen's hierarchy and language match Child, Teen or Adult/Guardian intent.
- [ ] Primary actions are limited and secondary features are progressively disclosed.
- [ ] Normal supporting copy is at least 14sp and interactive targets are at least 52dp.
- [ ] Shared controls and semantic theme resources are used; no page-level hard-coded colors.
- [ ] Every interactive surface is accessible to TalkBack and has a useful semantic description.
- [ ] Light and dark themes remain legible.
- [ ] Failed data loads do not masquerade as empty or successful states.
- [ ] Role and data visibility remain enforced by the API, not just by the UI.
- [ ] A rendered-device review has been completed for the relevant role.
