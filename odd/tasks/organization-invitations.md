# LAB-02a — explicit membership invitations (#175)

- No global account directory or existence confirmation at issuance, no signup grants, no real email; initial administrator trusted fixture only.
- Existing signed active target accepts purpose-bound 256-bit one-time opaque token, hash only at persistence, SQL clock expiry fixed 24h.
- Transactions serialize with RBAC writes; recheck issuer and target plus grant subset and immutable role-permission snapshot. Consumption/membership/grants and audit atomic.
- Scoped list/revoke; no token/hash in list/audit/URL/body logs/traces. HTTP no-store and UI ephemeral masked token.
- Typed Result/ROP for expected failures; no exception control flow, no new dependencies.
- Verify API/backend in two organizations, malicious cross-org and target, no privilege escalation, role changes, expiry/revocation/replay, concurrent consumption and issuer revocation, actual SQL + browser CI.
