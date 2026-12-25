# API throttling

The host partitions authenticated read, write and export limits by user ID; anonymous traffic, login and jobs use the remote IP. Each policy has a separate fixed-window budget and rejects excess traffic immediately (no queue).

Default requests per window: auth 10, read 100, write 30, export 5, jobs 20. The default window is 60 seconds. Set `RateLimiting__<policy>__PermitLimit` for policy-specific overrides and `RateLimiting__WindowSeconds` for the shared window size.

When running behind a reverse proxy, set `RateLimiting__TrustedProxies__0` (and further indexed entries if needed) to the exact trusted proxy IP addresses. Only one forwarding hop is accepted. Do not configure arbitrary public IP addresses or trust forwarded headers at another layer without validating the sender. Without a trusted proxy configuration, the client IP is taken directly from the connection.

HTTP 429 includes Retry-After. Clients should back off and must not automatically retry unsafe writes.
