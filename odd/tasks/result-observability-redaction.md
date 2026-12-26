# Result observability redaction (#205)

- Scope: shared mediator LoggingBehavior and DiagnosticsBehavior, installed ResulTus.Logging 1.10.0 and Diagnostics 1.11.1. No package or HTTP contract changes.
- Native logger wrapper is cached for each behavior, removing library-owned result error messages from both rendered and structured state. Keep levels, error code/type, failure alerts, ordinary logs and exception behavior unchanged.
- Cached diagnostic options suppress error status descriptions; preserve span identity, tags, metrics and original Result. This is not a general sanitizer.
- Regression: synthetic invalid filter column through both behaviors, verifying rendered and structured log fields, span status/tags/events, error identity, correlation and RFC 9457 detail. Existing validation/alert tests must remain green.
- Validation: locked restore, targeted tests and all PR CI checks; development and CI only.
