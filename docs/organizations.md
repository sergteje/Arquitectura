# Organizations: LAB-01

Organizations and memberships are an additive laboratory security foundation, not ERP domain data.
An authenticated caller can list their own active organizational memberships through
`GET /api/organizations` and explicitly resolve an organization through
`GET /api/organizations/{organizationId}/context`. IDs are positive BIGINT values, serialized as
decimal strings to prevent JavaScript precision loss. No organization is implicitly selected or
assigned on registration; a user without membership receives an empty list. No admission, membership
administration or role grants are exposed. These belong to the separate RBAC work.

Both procedures check the current SQL user, membership and organization are active. A valid bearer
token alone, a guessed organization ID, or arbitrary request headers cannot establish membership.
An unknown, inactive or non-member organization returns the same 404. Missing or nonpositive
scope cannot be resolved; the contract rejects null and nonpositive values (400), while a path
with no identifier does not map to the context endpoint. Database faults are failures, never grants.

Other modules may use the request-scoped `IOrganizationAccess.ResolveAsync` contract and must
provide the explicit organization ID; it checks membership each time. This is not an authoritative
cached grant or a transaction-wide guarantee. Future protected business changes must enforce their
organization predicate and authorization atomically with the database write. Existing global
Weather data is unchanged; this does not retrofit tenant isolation into existing endpoints.

The schema contains no seeded organizations or memberships. Integration tests create two
disposable fictitious organizations and users against the development/CI SQL database, then
remove the organization fixtures. No production rollout or tenant migration is implied.
