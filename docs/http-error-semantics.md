# HTTP error and diagnostic compatibility

The mediator diagnostic behavior wraps the contract-validation behavior, so success, handler failure and validation rejection use the same ResulTus span and outcome tags. The validation failure mapper still logs field names without rejected values.

The shared logging behavior uses `WithoutResultErrorMessages()` from ResulTus.Logging and the diagnostic behavior sets `SuppressErrorMessages = true`. Result error text (including dynamic client-supplied values) is omitted from both rendered/structured logs and the span status description. Error codes, types, trace correlation, metrics and the original RFC 9457 response remain intact. These options are not general-purpose sanitizers: existing request/body/exception controls still apply.

SQL classifications continue to use stable problem codes. Generic persistence failures now use an unexpected error (HTTP 500), not a caller failure (HTTP 400). Data validation remains 400, conflicts remain 409, timeout remains 504. The existing `RETRY_EXHAUSTED` and `JOBS_UNAVAILABLE` codes map to 503. The database-unavailable category also includes permanent configuration failures, so it remains 500 until transient and permanent cases can be reliably distinguished.

Clients must handle 5xx responses as server errors instead of assuming they are invalid input. Do not retry non-idempotent operations automatically. Review this HTTP status compatibility change as part of the next release.
