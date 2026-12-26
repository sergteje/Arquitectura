# ResulTus async composition adoption (#236)

Objective: use the already-consumed, published ResulTus 1.9.0 / Extensions 1.10.0 APIs in the application without changing outcomes, cancellation precedence, shipped contracts or SQL authority. Base `f4a6a99065474bd47e3b6c7a0e8fb97044fd6c4f`. Independent of the package upgrade #235 and other adoption slices.

## Scope and acceptance

- S1 — 16 boundaries that captured a Result into a nested Result and flattened it now use `TryResultAsync`. Leave scalar-producing TryAsync calls, existing classifiers, exceptional (including cancellation) semantics, transaction/disposal boundaries and durable recovery unchanged.
- S2 — 8 explicit nullable-reference success checks now use `RequireValue`: PDF report/row/text, import payload, grid preference payload, create/update grid view payload and invitation token. Preserve first error and nested required-member checks. This is not a request to reject intentionally nullable successful results (optional data or null marker).
- S3 — DataTable worker's alternate scoped lookup uses `RecoverResultAsync` only for `EXPORT_NOT_FOUND` and an existing scoped repository. Return the original failure for all other errors. Observe an already-dispatched primary result before further cancellation checks, and use the exact caller token for the alternate operation.
- S4 — Direct asynchronous binds in WorkContext and LabRequestImportReader replace five success/failure-to-Task matches. Their synchronous validations continue to precede cancellation exactly as before; private closures pass the original token to the persistence/reader. Preserve stream ownership/disposal on every path. No replacement of unrelated branches, leases, protocol adapters or SQL status mapping.
- S5 — Tests cover full original domain errors, pre- and in-operation cancellation, classifier/logging behavior, table-before-null validation, source failure/disposal before cancellation, and global/scoped export eligibility, alternate failures and cancellation races. Existing tests also cover committed durable wake/hints, rollback and outbox error redaction. Merge gates remain unchanged.

## Verification

Existing public packages only; no new dependencies, no lock/version changes. CI builds/tests and security checks for the exact PR head are required, plus the existing coverage/SQL/Redis/browser gates. No production deployment. No branch deletion. This task does not include metadata, mediator filters, strict mapping or frontend changes.
