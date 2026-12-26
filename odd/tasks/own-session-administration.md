# LAB-04a — Own-session administration (#176)

- Only the current authenticated and still-active signed session can list
  or revoke own refresh sessions. Identity and current session are taken
  from bearer claims, never from target input.
- SQL procedures serialize using the user-first order and recheck active
  account/session and target ownership. Revocation has explicit Result
  outcomes (success, stale, unavailable, invalid request); contradictory broad scope and target are rejected even at the SQL boundary; no business
  exception or PII disclosure.
- Minimal response: opaque ID necessary for individual revocation, UTC
  refresh expiry, current flag. UI displays only an abbreviated ID.
- Individual, other-session and all-session revocation with confirmation in
  the es-ES/en-US localized account toolbar. Actual list is refreshed after mutation, and
  revoking the current session clears local auth state with an epoch guard.
- Existing access JWT lifecycle remains unchanged; no promise of immediate
  global access invalidation. Fresh login after revocation remains possible.

Validation: ordinary handler and API boundary tests, generated ResulTus
concrete dispatch, Dapper failure/cancellation, AuthLive two users/devices
(including foreign target, stale bearer, concurrent rotation, own/all
revocation), browser actual account toolbar -> revoke others/all -> new login.
No new dependencies, production deployment, or real accounts.
