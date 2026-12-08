# FamilyOS legal documents — draft set

**Status: DRAFT — NOT READY FOR PUBLICATION OR USER ACCEPTANCE**

These working drafts are product/legal review material, not legal advice. They must be reviewed and approved by qualified counsel for the jurisdictions where FamilyOS will be offered before they are presented as binding agreements.

## Required publication details

Replace every bracketed placeholder before publication:

- [LEGAL ENTITY NAME] — the legal person or company operating FamilyOS
- [MAILING ADDRESS] — legal notice address
- [CONTACT EMAIL] — monitored privacy/legal contact
- [SUPPORT EMAIL] — monitored customer support contact
- [EFFECTIVE DATE] and document version
- [PUBLIC PRIVACY POLICY URL], [TERMS URL], [EULA URL], [BILLING TERMS URL], [ACCEPTABLE USE URL]
- [DATA PROCESSORS] and their actual purposes/locations
- [RETENTION PERIODS], backup deletion windows, and any legally required retention
- [CHILDREN'S PRIVACY CONTACT / PROCESS] if applicable

Do not ship or collect legal acceptance while placeholders remain.

## Document set

The five required onboarding agreements are versioned as `draft-2026-12-08.1` in the current implementation. The version identifiers are deliberately marked draft and must be replaced when counsel-approved documents are published. The onboarding checkbox covers documents 1–5; document 6 is never included in that checkbox.

1. [Terms of Service](TERMS_OF_SERVICE.md) — account, household, user responsibilities, service limitations, dispute terms.
2. [Privacy Policy](PRIVACY_POLICY.md) — data collected, purposes, sharing, security, retention, rights and contact.
3. [End User License Agreement](END_USER_LICENSE_AGREEMENT.md) — app license, restrictions, ownership and third-party components.
4. [Subscription and Billing Terms](SUBSCRIPTION_BILLING_TERMS.md) — recurring price, renewal, trial, cancellation, refunds and store billing.
5. [Acceptable Use Policy](ACCEPTABLE_USE_POLICY.md) — prohibited conduct and safety expectations.
6. [Location and Safety Consent](LOCATION_AND_SAFETY_CONSENT.md) — separate, optional, per-member location consent; not bundled into general acceptance.

## Acceptance design requirements

- Present the Terms of Service, Privacy Policy, EULA, Subscription and Billing Terms, and Acceptable Use Policy with direct readable links and version numbers.
- Require one affirmative, unchecked-by-default checkbox before subscription checkout/first paid access. The checkbox covers the five required agreements (documents 1–5), with an individual readable link beside each. Record the exact server-owned document versions, UTC timestamp, authenticated user/account identifier, household when present, app version, and acceptance method in an append-only server record. Repeated submissions for the same user/version set must be idempotent.
- Do not infer agreement from continued use, pre-check boxes, or treat opening a document as acceptance.
- Subscription disclosures must be shown before purchase; use the exact localized Google Play price and cadence. The Play purchase confirmation is not a substitute for clear in-app disclosure.
- Location sharing, notifications, contacts, camera, microphone, and other sensitive permissions must be separately explained and requested only when the feature is enabled. Location sharing must remain independently revocable by each member.
- Keep acceptance history append-only. A material document revision requires renewed acceptance before continued use where legally required.
- Provide accessible links to the current documents in Settings and during onboarding.
- Provide an in-app account/data deletion request path and explain exceptions and backup retention.

## Product/legal review still required

Confirm governing law, venue/arbitration strategy, consumer cancellation rules, automatic-renewal disclosures, tax handling, refund process, child/family account model, age requirements, data controller/processor roles, international transfers, analytics/telemetry, precise location retention, emergency-feature disclaimers, and how legal requests are handled.

The current onboarding implementation records the five `draft-2026-12-08.1` versions for internal integration testing only. This repository draft set is not a substitute for an attorney-approved policy or a complete privacy compliance assessment. Do not ship or collect binding user acceptance while any placeholder remains.
