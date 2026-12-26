# LAB-06 — Neutral aggregate (#154)

Depends on #149 and #150. Provide a disposable laboratory's header and ordered text lines, not ERP.

- Tenant-aware BIGINT identity and composite foreign key.
- Explicit authenticated read/write permissions enforced atomically in SQL transactions.
- List, read, create and replace draft content, bounded ResulTus contracts, decimal-string identities
  and exact hexadecimal rowversion compare-and-swap. Conflicts 409, no delete or transitions.
- Dapper stored procedures, additive DACPAC, no EF; test isolation, real API/SQL, rollback after
  partial attempted work, stale concurrent writes and architecture contracts.
- No production rollout, no organizational data seed or Weather tenant migration.

## Consumer feedback: Contracts and generated Mediator

A concrete generated `IMediator.Send<TRequest, Result<TResponse, RequestError>>` dispatch
probe demonstrated that a nullable missing version was not rejected by a standalone
`.Must(IsVersion)` rule. The service's defensive Result still rejected it, but the
intended contract-level response is a validation failure. For required nullable or
potentially absent inputs, declare `.NotNull().Must(predicate)`; use `.Must(predicate)`
alone only when absence is allowed. Declare the required body rule and guard nested
rules with `When(body is not null)`. This is a consumption pattern rather than
a reported package defect.

`LabRequestGeneratedDispatchTests` checks both successful generated dispatches and
validation failures for missing body, subject, lines and version, plus missing actor,
permission and optimistic-concurrency Result failures. No exception is needed for
normal validation, authorization or domain conflicts. The repository converts genuine
SQL/infrastructure faults into Results; cancellation remains cancellation.
