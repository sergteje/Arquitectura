# LAB-09 — Functional request audit and local outbox

This development/CI laboratory records the actor and explicit organization of a successful
request creation, content replacement, or first neutral submission. It does **not** copy request
content (subject, notes, line text), user credentials, HTTP headers, exception details, or contact
information into the functional audit/outbox. The record contains entity identity/type, action,
before/after state, line counts and rowversions, opaque server-generated correlation identifier and UTC time.
Correlation is a new bounded 32-hex opaque server UUID for each mutation, linked to the active
Activity via `lab.audit.correlation`. Neither incoming `traceparent` nor `X-Correlation-Id` supplies it.
The actor is obtained by the authenticated server path; the candidate recipient is resolved from the persisted request creator, not an API argument.

The authorized SQL create/update procedure and the submission's existing IUnitOfWork transaction
call the internal change-recording procedure in the same transaction. An event ID is generated
once and links the audit and outbox row. A failed mutation/audit/outbox insert rolls everything
back. Replaying a successful submission receipt does not create another functional event. Telemetry gets
the original audit correlation only after the authorized replay commits; receipts from before
LAB-09 without an audit row have no event tag and no artificial backfill.
No operational log is duplicated into the audit.

## Delivery and recovery

- LabRequestOutbox stores durable event IDs, candidate recipients and delivery state. A bounded
  claim selects up to 20 due events per worker pass (SQL max 50), increments attempts, generates a
  **new** lease token per claim and writes expiry (worker 120 seconds; SQL 10–120). Database UTC is
  authoritative. Claim sets fresh expiry after locking selected rows; receipt, ack and retry
  sample the deadline after obtaining the row lock. Claim commits before consumer execution; no SQL lease/organization lock is held
  by the worker across a call to a receiver.
- A configured periodic worker polls every 15 seconds only when the database is configured and
  LabRequests:Outbox:Enabled is not false. Each required receiver name is registered independently
  using LabRequestOutboxConsumerRequirement; duplicate, missing or undeclared receiver prevents
  claiming rather than silently marking work complete. All registered receivers must succeed.
- The initial lab-audit-local receiver records a local idempotent marker keyed by EventId. It
  does not send anything to a person or external service. The receipt SQL requires the **current
  unexpired lease**. Completion also requires that marker. If a failure or cancellation occurs
  after receipt but before completion, the same event can be reclaimed with a different lease
  and recorded again harmlessly. Stale tokens cannot acknowledge, fail, or write new receipts.
- Ordinary receiver failures schedule bounded backoff (30, 60, 120, 240 seconds). A fifth failed
  attempt dead-letters the event; an expired fifth lease also becomes dead on a later pass.
  Cancellation/crash leaves a lease for recovery, not an assumed successful effect. There are no
  automatic unbounded retries, no broker, no destructive redrive endpoint and no payload logging.

## Consumer contract for LAB-13 notifications

ILabRequestOutboxConsumer lives in BuildingBlocks.Abstractions.Jobs. The event DTO includes
EventId, organization, actor, candidate recipient, request ID, event type (lab-request.created,
lab-request.updated, lab-request.submitted, lab-request.approved, lab-request.rejected, lab-request.executed), state, occurrence, correlation and lease metadata.
The DTO is internal, not a notification payload. A user-visible consumer **must reload** audit,
outbox and current source/recipient metadata by EventId and LeaseId from SQL, acquire the same
organization lock as RBAC/mutations and recheck active current lease, membership and applicable
source/notification permissions atomically with the recipient's durable deduplicated effect.
The healthy receiver returns success for an idempotent already-processed event or an intentionally
excluded/revoked recipient (after current SQL checks); an unexpected failure returns Result failure.
No receiver is allowed to trust recipient identity or event content supplied by a caller.
A newly enabled notification receiver handles eligible pending/reclaimed and future events.
Previously completed events are not redriven or automatically replayed to users. No notification receiver is added in LAB-09.

## Diagnostic read-only inspection (development/CI)

    SELECT State, COUNT_BIG(*) FROM dbo.LabRequestOutbox GROUP BY State;

    SELECT TOP (100) EventId, State, AttemptCount, NextAttemptUtc, LeaseUntilUtc, CompletedAtUtc,
    LastErrorCode FROM dbo.LabRequestOutbox ORDER BY NextAttemptUtc, EventId;

These show pending, leased, completed and dead events without exposing functional body content,
stack traces or recipient identity. Retention and deliberate redrive policy for future product
work are separate decisions. Tests use fictional users/organizations and simulate actual failures
and lease expiry only in disposable CI SQL; no production deployment or real notifications.
