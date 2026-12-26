# LAB-05 — Account recovery and email verification (#153)

## Outcome and invariants

- Anonymous request acknowledges valid-format addresses identically without
  synchronous account lookup, including unknown and disabled accounts,
  disabled delivery and queue saturation.
- Development-only off-by-default delivery; existing IEmailSender, fake
  mailbox/local loopback synthetic only, never real mail.
- Bounded volatile queue, no Hangfire arguments, raw token in mail and browser
  memory only. Loss/retry behavior documented; no speculative durable outbox.
- Random 256-bit purpose-bound SHA-256 verifier linked to the exact email.
  SQL-authoritative expiry, one-minute cooldown, one token per account/purpose.
- Account row is locked before session/token rows. Password reset consumes the
  exact unexpired verifier, changes the credential, and revokes refresh sessions
  in one transaction. Password change invalidates pending reset links.
- Email verification is additive and idempotent on account state; token replay
  is rejected. Existing unverified accounts continue signing in.
- Trusted configured frontend origin; URL fragment is cleared and no credential
  is logged, stored in browser storage, or sent in query strings.

## Validation

- AuthLive real SQL/HTTP with fake mail capture: anonymous enumeration
  response, disabled accounts, expired/wrong-purpose/replayed tokens, hashed
  persistence, racing resets and password changes, new login and refresh revoke.
- Ordinary repository/handler/worker tests for stable results and safe transport.
- Playwright actual recovery panels: accepted request, verify/reset token using
  the real issuance stored procedure seeded with a hash in disposable CI only,
  validation, new sign-in, and session revocation. No real email, external
  SMTP, production deployment or new dependencies.

- Exact generated ResulTus consumer registration tested in isolated ServiceCollection with Transient mediator, scoped repository isolation across two scopes, real validation and handler dispatch; Host retains default Scoped. Secure startup configuration and existing IEmailSender/shared-dedup registration also verified without any network transport.
