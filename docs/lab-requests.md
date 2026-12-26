# LAB-06 — Neutral requests

This development/CI laboratory provides a neutral aggregate, not ERP functionality: a subject,
optional notes and 1–50 ordered text lines. No sales, logistics, financial or inventory fields.
New requests are draft. LAB-08 adds submission; LAB-18 adds neutral approval, rejection, execution and safe history. See [the workflow contract](lab-request-workflow.md). No delete endpoint.

Use the bearer routes under `/api/organizations/{organizationId}/lab-requests`. GET lists the
caller-authorized organization's summaries, optionally `?page=1&pageSize=20`; GET with a request ID
returns its detail. POST creates a draft and PUT replaces its editable content and lines atomically.
A write requires both `requests.read` and `requests.write`, as both write responses return detail.
A read requires `requests.read`. SQL verifies the active user, membership, organization and effective
permission under a serializable organization lock shared with RBAC. The Host organization-path security middleware marks responses as private/no-store. No client-supplied actor or
organization field, default scope or ambient grant can substitute. Unavailable organization/request
identities yield 404; an active member lacking permission receives 403. No global Weather changes.

Organizations/request IDs are positive BIGINT values represented by decimal strings in JSON;
route IDs are explicit. The response's exact 16-character hexadecimal `version` represents SQL
rowversion, not a time. Send this token in PUT. A stale/noneditable draft returns 409 and must be
reloaded; callers must not automatically retry with a different token. POST rejects a supplied
version. SQL validates bounded content as well as ResulTus request contracts. Subject and line
texts are 1–200 characters, notes up to 1000, and pages 1–1000000 with sizes 1–100.

SQL Server changes consist of additive LabRequests and LabRequestLines tables and read/save stored
procedures. The composite (OrganizationId, RequestId) foreign key prevents a line belonging to a
different organization. Mutation and authorization are in one transaction using XACT_ABORT; SQL
captures the result before COMMIT so the returned version/lines represent the committed change.
No persisted request is returned on a failed or conflicting write. Test fixtures are fictitious
and confined to disposable development/CI SQL; the application contains no fixture seeds.

## ResulTus consumer note

For required possibly absent properties, use `.NotNull().Must(predicate)` in Contracts;
a predicate alone can be skipped for null. A generated concrete mediator dispatch
regression test covers absent body, subject, lines and version, and confirms that
validation/authorization/optimistic-concurrency failures travel as Results, not exceptions.


## LAB-08: explicit idempotent submission

`POST /api/organizations/{organizationId}/lab-requests/{requestId}/submit` moves only draft to
submitted. Send the exact prior version in JSON and an opaque `Idempotency-Key` header of 1–128
ASCII letters/digits or `._:-` characters. Reusing the same key with the same request ID and original
version returns the exact committed response, even if the request has since advanced. Case of the
hexadecimal version is immaterial; key case is significant. Reuse with a different payload yields
`LAB_REQUEST_IDEMPOTENCY_CONFLICT` (409); a stale version or non-draft request with a new key yields
`LAB_REQUEST_CONFLICT` (409). No failed mutation reserves a key. No automatic retry of writes.

The command invokes a single SQL stored procedure inside the existing IUnitOfWork transaction.
SQL locks and reauthorizes the active organization, current actor, membership and both request
permissions **before receipt lookup or replay**, so a revoked actor cannot retrieve a prior
receipt. The scoped primary key identifies actor, organization, operation and key; SHA-256 over
fixed-width request ID and version distinguishes request data. The transition and JSON result are
saved together; the application commits only after validating the returned infrastructure response.
A SQL/commit interruption can be resolved by the caller explicitly retrying with the same key and
payload. A successful response is not reconstructed from mutable current data. LAB-18 follows the same
receipt contract for distinct approval/rejection/execution operations. No nested commits, ERP logic,
generalized distributed idempotency framework or production rollout. Receipts remain with
the disposable lab request; retention/deletion policy belongs to future work.
