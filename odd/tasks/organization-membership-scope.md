# LAB-01 — explicit organization membership scope (#149)

- Add a minimal Organizations module with independent core, API and infrastructure boundaries.
- Persist BIGINT organization identity, active state and explicit existing-user membership in SQL Server.
- Dapper stored procedures resolve only active organization/membership/user.
- List the authenticated caller's memberships and resolve an explicit requested organization, deny missing or invalid scope, non-members, revoked and inactive entities.
- Do not infer access from registration, JWT organization claims, headers, or organization existence. No role grants, administration, default organization, Weather scoping, or ERP features.
- Verify unit contracts, architecture boundaries, locked restores and real SQL/HTTP isolation with two fictional organizations/users. Track subsequent RBAC and selector work separately.
