# Export recovery Result boundary (#243)

## Objective and verified baseline

The 27 December 00:51 request to review explicit exceptions led to a read-only inventory of master `f4a6a99065474bd47e3b6c7a0e8fb97044fd6c4f`: 51 explicit throw-new occurrences in 312 production C# files. One unnecessary Result-to-exception conversion was identified: ExportRecoveryService turned a classified reservation failure into InvalidOperationException and immediately caught it inside the periodic loop.

## Design

- Return Result from each recovery pass, keeping the original classified reservation error and using Ensure to reject a null success with EXPORT_ERROR.
- Log a stable error code on a failed pass and keep the existing timer, defensive exceptional catch and best-effort per-reservation enqueue behavior.
- Pass the original caller cancellation token to SQL and check cancellation before reservation, after reservation and before each enqueue and cleanup. No cleanup or enqueues after an unsuccessful or null reservation.
- Failed queue entries remain eligible via the existing durable reservation expiry; other entries are not skipped. No changes to Hangfire terminal-state semantics, stored procedures, public HTTP/API contracts, package dependencies or unrelated ROP adoption.
- Leave exceptions required by Stream/JSON protocols, invalid database response invariants, startup configuration and cancellation unchanged.

## Verification

- Initial exact CI exposed CS8620 for calling RequireValue on an already non-nullable Result<List<ExportDispatch>>. Keep the existing repository contract and use a defensive Ensure instead; no suppression or artificial nullable widening.

- Extend DataTableExportTests to distinguish original error identity from null-success fallback; preserve an aged file until a successful retry.
- Test cancellation before reservation, after a claim and during dispatch, including exact token, no subsequent enqueue or file cleanup.
- Preserve the existing queue-failure scenario and verify a later reservation/dispatch; check positive recovery after an initial enqueue failure.
- Run the full repository CI, including GitGuardian, on the exact PR head before merge. Local test execution is not claimed in this record.
