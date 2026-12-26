# LAB-08 — Idempotent neutral transition (#156)

Depends on #154. Use existing IUnitOfWork and a single SQL transaction for draft→submitted, including
the receipt keyed by actor/organization/operation/key. SQL validates canonical request data and
rechecks active membership and read/write permissions before lookup/replay. Exact same payload
replays the committed response; incompatible use yields 409 Result; stale transition returns 409
without receipt. Genuine failures/cancellation rollback; no expected-flow exceptions or blind
write retries. Tests: concurrent exact replay, mismatched key, cross-org and revoked rights, atomic
failure after mutation before receipt, retry, and concrete source-generated mediator dispatch.
No approval or ERP domain changes. This receipt is local to LAB-08, distinct from LAB-12b's
immutable import preview commit receipt.
