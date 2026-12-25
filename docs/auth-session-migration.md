# Refresh-token deployment

Publishing the database DACPAC invalidates previously stored plaintext refresh credentials and malformed verifiers. Such users must authenticate again. Well-formed SHA-256 verifiers are preserved on repeated publishes. Back up the database before schema deployment and review any custom authentication integrations.

The Auth lifecycle workflow uses disposable SQL/Redis, repeats the DACPAC publish with synthetic legacy and hashed verifiers, and tests registration, login, refresh, concurrent replay, expiry, logout and configured JWT lifetime through the real HTTP endpoints.

Current limitation: the persistence model still has one refresh-verifier slot per user. Login replaces the previous refresh token, and logout revokes that account's refresh slot; concurrently independent device sessions and per-session revocation require a separate session table and a session identifier in the JWT. Browser credentials live only in memory, so a full reload requires login again. Existing access tokens remain usable until their configured expiry; revocation here applies to refresh credentials.
