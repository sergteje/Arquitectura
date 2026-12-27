# Mediator compile-time marker filtering (#246)

Objective: apply already-consumed ResulTus.Mediator 1.11.0 / SourceGenerators 1.12.0 selective pipeline registration to the existing marker contracts. Base `54d75d0b50a3166780440bdf64ef9ae8080e9227` (ROP adoption complete).

- Resilience order 30 includes only `IResilientRequest`. The current generated graph must register the two Weather read request closures and no others. Preserve the runtime marker guard for direct invocations, transient classifications, keyed/default policies and cancellation.
- Cache invalidation order 40 includes only `ICacheInvalidatingRequest`. The graph must register the three Weather write request closures and no others. Preserve direct guard, success-only invalidation, prefix list and caller-independent postcommit cache token.
- Verify the actual generated service collection contains the exact five selected concrete closed types (scoped lifetime), preserves existing diagnostics/logging order and does not register unselected combinations. Verify real generated dispatch with mocked Weather dependencies: transient read failure retries, failed write never retries or invalidates, successful write invalidates exactly once despite caller cancellation after commit. Existing direct behavior tests are retained.
- No new library, package/version/lock change, business contract, configuration change or generated source checked in. No production deployment. Full exact-head CI required before merge. 
