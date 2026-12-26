# LAB-16 — Typed custom fields (#164)

- Neutral requests only. Fixed five types and normalized scoped tables; no dynamic SQL, formulas, ERP domain or dynamic grid metadata.
- Admin schema grant independent from row/Notes access, immutable type/enum codes, active/inactive lifecycle and bounded definitions/options. Optimistic schema rowversion; required tightening must preserve persisted records.
- Full active-value replacement within the request CAS and audit/outbox transaction, missing/foreign/inactive/duplicate/type/required failures expressed as Result codes. Optional null absent; inactive historical values retained.
- GET detail only projects values under the current Notes mask; safe exception logging and typed-record redaction. Submit checks required invariants before first transition.
- Exact decimal strings, ISO dates, booleans and BIGINT identity survive browser JSON without numeric coercion.
- Ordinary rules, service, Dapper projection, actual endpoint and generated mediator tests plus disposable SQL/HTTP/browser acceptance and concurrent rollback cases. Fixed import templates cannot silently omit required fields. No new dependency or production deployment.
