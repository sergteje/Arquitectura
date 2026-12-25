-- Legacy account-wide credentials have no session identity and must not survive migration.
-- Keep deprecated nullable columns for an additive deployment; never write credentials to them.
UPDATE dbo.Users SET RefreshToken = NULL, RefreshTokenExpiresAt = NULL
WHERE RefreshToken IS NOT NULL OR RefreshTokenExpiresAt IS NOT NULL;
GO
