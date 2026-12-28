# Backend time policy (TIME-01)

Use the shared, replaceable singleton `TimeProvider` for application UTC date validation, issuance and response expiry, export readiness, deliberate file recovery touches, worker timers and alert timestamps. Resolve it through DI; tests can supply `FakeTimeProvider` without waiting for wall-clock time. Retain the timing and authorization semantics of each operation, including the distinction between the legacy export's inclusive expiry and the scoped export's strict expiry. Check expiry after the asynchronous lookup. The JWT response expiry must equal the signed token's encoded `exp`, not a second application clock read.

- Elapsed-time diagnostics use monotonic `Stopwatch` rather than wall-clock subtraction.
- SQL remains authoritative for persisted transactions, leases, credential rotation and database expiry. A fake application clock does not change SQL Server's clock or token validation by IdentityModel. The JWT bearer and issuer/signature/lifetime security checks remain unchanged.
- The initial filesystem write gets its timestamp from the OS. Only intentional touches of already published files and cleanup cutoff computation use the injected clock. Polling, recovery and cancellation remain bounded; Weather's four simulated demo-job delays are not business timestamps.

## Legacy entity audit timestamps

Three compatibility wall-clock calls remain in `BuildingBlocks.Abstractions/Domain/Entity.cs`:

- `AuditableEntity.CreatedAt` initialization;
- `MarkAsDeleted` updates `UpdatedAt`;
- `MarkAsUpdated` updates `UpdatedAt`.

These methods have only test callers today. The sole concrete product subclass is Auth's `User`. Dapper hydrates it with a parameterless constructor and persisted audit columns; registration does not write the entity's in-memory `CreatedAt` to SQL. The existing `dbo.Users.CreatedAt` column is nullable `DATETIME` with a `GETDATE()` default (server time, not guaranteed UTC). The registration DTO does not expose it. The legacy defaults are therefore retained for compatibility rather than silently materializing unknown timestamps as year 0001, changing the domain API or claiming a fake clock controls persisted timestamps. A separate persisted-UTC/legacy-null policy is required before changing this contract; do not reinterpret historical timestamps without evidence.

Operational audit log timestamps are supplied by the logging infrastructure; request duration remains monotonic. The functional database audit/outbox remains an independent durable record.
