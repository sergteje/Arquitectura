# LAB-09 — Functional audit and reliable local outbox (#157)

Depends on #154 and #156. Audit and create one stable durable event in the **same transaction**
as each successful create/update/first submit. No duplicate event on idempotency replay. Capture
only actor, org, entity identity/type, state/count/version before/after, bounded server-generated opaque correlation ID
and UTC. No Notes/body/PII or technical stack duplication. Recipient is derived from the persisted
request owner; worker never accepts external recipient input.

Claim bounded batches with fenced expiring lease, bounded attempts/backoff and terminal dead state.
The initial required receiver creates a durable idempotent local receipt. Every explicitly declared
receiver must be present and succeed before completion; stale tokens fail closed. No actual
notifications until #161; new receivers do not replay completed local history. Verify real SQL/API
atomicity, failed outbox insert rollback, crash after commit before publish/ack, lease recovery,
duplicate receipt, bound retries/dead-letter and actual periodic worker dispatch. Result/ROP for
expected failures; only exceptional infrastructure failures/cancellation escape native operations.
