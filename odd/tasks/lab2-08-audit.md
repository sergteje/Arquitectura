# LAB2-08 Functional audit center (#217)

Read-only paginated projection of existing durable LabRequestAudit rows, with exact request identity,
actor identity, action, occurrence time and before/after state and line counts. Creation has no previous
image and presents that explicitly. No subject, notes, line text, custom values, credentials, correlation,
outbox or technical diagnostic fields. Existing audit records already contain state/line counts, so no
backfill and no audit mutation is needed. No export until equivalent authorization is implemented.

The dedicated requests.audit.read grant supplements requests.read (broad) or requests.read.own;
neither grants the other. Existing roles are unchanged; SQL checks active membership and both grants
under the organization's serialization lock before count and page. Request, actor and exact action
filters are allowlisted; IDs use canonical decimal strings in browser JSON. Foreign identities are
indistinguishable from absent filtered rows. UI data is scoped by identity, lease, organization, grants
and locale, cancelled and invalidated on revocation.
