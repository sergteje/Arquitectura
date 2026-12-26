# LAB-18 — Neutral request approval workflow

This is a fictional development/CI laboratory, not ERP processing. A request has an explicit
organization and one of five neutral states:

| Action | Required source | Target | Current permission checks |
| --- | --- | --- | --- |
| submit | draft | submitted | requests.read + requests.write |
| approve | submitted | approved | requests.read + requests.approve |
| reject | submitted | rejected | requests.read + requests.approve |
| execute | approved | executed | requests.read + requests.execute |

Rejected/executed are terminal. Draft content replacement remains the existing rowversion-CAS
operation and requires broad read, write and Notes permission. Transitions return compact
receipts, not Notes or custom values, so they do not grant or require the Notes column grant.
The creator **or original submitting actor** cannot approve or reject the request even if
granted approval permission. Execute has its own explicit permission; no implicit approval,
submission or administration follows from it. All nonmembers/inactive actors or organizations
remain unavailable. The SQL transaction is authoritative, not the browser flags or workflow
preflight. Existing custom field completeness checks still apply to first submission.

## Result orchestration and durable transaction

The core module uses the project's own MIT ResulTus.Workflow 0.3.1 (net11 dependency only
existing ResulTus core 1.8.0), without a broker, scheduler or external workflow engine. A typed
workflow validates the command, loads an authorized private snapshot, conditionally checks
approval separation, then invokes exactly one terminal SQL unit of work. Workflow failures
preserve the underlying Result error; cancellation is not a business rejection. Preflight
reads do not mutate external state and there is nothing to compensate. No retries or fake
compensations are hidden in the workflow.

SQL rechecks the signed actor, active organization/membership and current action-specific and
broad-read permission under the same org lock as RBAC/mutations. It validates immutable
submitter/creator separation and checks the scoped receipt before applying state/version CAS.
The idempotency key is 1–128 ordinal ASCII letters, digits or `._:-`; scope is org, actor,
operation, key, with canonical request identity + original binary rowversion payload hash.
An exact replay after current authorization returns the original compact committed response
and its original persisted audit correlation even if the request has since advanced. A
different payload under the same key is a conflict. An uncommitted operation leaves no
receipt; a deliberate retry after an uncertain result must reuse the original key/version.
A changed state or CAS version with a new key requires reload, not an automatic retry.

The single SQL transaction records the state transition, exact receipt, safe functional audit
and durable outbox event. Expected conflicts/denials/validation are Results; a genuinely
exceptional storage failure rolls the transaction back. A failure after commit but before
response or publish is recovered by the receipt/outbox, not by undoing a committed action.
Execution changes only the neutral request state. No stocks, accounting, fiscal logic,
business messages or external actions are introduced. Request events extend the existing
safe event catalogue with `lab-request.approved`, `lab-request.rejected` and
`lab-request.executed`, processed by the existing local authorized receiver contract.

## HTTP and history

- POST `/api/organizations/{orgId}/lab-requests/{requestId}/submit` remains unchanged.
- POST `/api/organizations/{orgId}/lab-requests/{requestId}/transitions/{action}`, where action
  is exactly approve, reject or execute, requires `Idempotency-Key` and JSON `{ "version": "...16 hex..." }`.
  The compact 200 response contains decimal-string org/request IDs, target state, new version
  and transitionedAtUtc. Separation failure is a typed 403 LAB_REQUEST_SEPARATION_REQUIRED,
  stale state/version is 409 LAB_REQUEST_CONFLICT, mismatching key payload is
  409 LAB_REQUEST_IDEMPOTENCY_CONFLICT.
- GET `/api/organizations/{orgId}/lab-requests/{requestId}/history?page=1&pageSize=20`
  is a current scoped reader using the same broad/own policy as direct request detail.
  pageSize is bounded 1–50, page 1–1,000,000. It returns safe action, before/after state and UTC,
  ordered by persisted AuditId descending (deterministic ties), with total count and explicit
  empty arrays. It never returns raw actor IDs, body/custom values, rowversions, correlation
  or audit IDs. Foreign/cross-org and revoked actors cannot see the event count. There is no
  synthetic history for rows that predate audit adoption.

Detail action flags are server-computed conveniences, not grants; UI reloads current detail
after receipt/replay rather than assuming an old receipt represents current state.

## Upgrade notes

A nullable SubmittedByUserId is populated on first submit. Existing laboratory submitted rows
from before this workflow can recover the original submit actor from UpdatedByUserId because
draft content could not be changed after submission. The additive publish backfills once,
without inventing audit history or modifying existing receipts. A legacy rowversion changes
on backfill; reload current state before a new CAS. The transition also safely handles an
unbackfilled submitted row under the same rule and permanently records the actor on first
approval/rejection. Previously completed notification history is never redriven automatically.

All verification is with fictional users and organizations in development/CI. No production deploy.
