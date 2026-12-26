# LAB-02 — scoped role administration (#150)

- SQL composite foreign keys, finite exact permission codes, current actor/org/membership on every check.
- Organization responses are private/no-store, including denials. No cached or implicit grant; provide composable request-scoped authorization and SQL function for future transactional operations.
- Role creation/edit and existing-member state/role replacement require their respective management permission and may not alter or assign rights outside the actor's effective grant.
- Serialize scoped mutations, protect the last active administrator and record minimal atomic audit metadata.
- No directory discovery, invitations, self-admission, real credentials or production deployment; bootstrap fixtures only.
- Exercise two organizations, revocation with existing bearer, separate role/member permissions, unknown and malformed IDs, cross-organization FK, concurrent demotions, atomic rollback, and audit through AuthLive.
