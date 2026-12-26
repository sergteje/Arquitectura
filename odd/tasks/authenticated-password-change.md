# LAB-04 — Authenticated password change (#152)

## Outcome

The architecture lab provides an authenticated, Spanish-language change-password
dialog in the account toolbar and an RFC 9457 API under the Auth module. This
is a reusable platform capability, not a workflow specific to ERP or Nexara.

## Invariants

- Identity and stable session ID come only from the signed access token.
- The active session and account are checked before password verification and
  checked again inside the atomic SQL commit.
- Registration and password change share the existing minimum length policy.
- Existing PBKDF2/legacy verification and new PBKDF2 hashing are reused.
- An atomic binary hash CAS updates the credential and deletes all refresh
  sessions. Login, refresh rotation and logout serialize on the same user row.
  The initial refresh owner lookup is nonlocking and advisory only;
  recheck the active account and exact hash/owner/expiry under transaction.
- Failed verification, stale sessions and losing concurrent mutations never
  change account credentials. No password, hash or token is logged.
- Existing access JWTs naturally expire; the sensitive endpoint rejects
  revoked sessions immediately. The UI clears the current session on success.

## Validation

- Handler regressions for current password, same password, stale session and
  failed CAS.
- AuthLive disposable SQL/API tests for anonymous, weak, wrong and unchanged
  passwords, logout, concurrent mutation/refresh/login, four rounds of four concurrent
  rotations with exactly one winner, refresh-vs-logout, deterministic stale
  hash CAS, and subsequent login.
- Playwright actual account toolbar -> password dialog -> new login, with
  validation, refresh revoke and old login rejected.
- No new third-party dependencies, production deployment or real accounts.
