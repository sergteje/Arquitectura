-- =============================================
-- Audit: legacy unsalted SHA-256 password hashes
-- Read-only maintenance query. Accounts with a legacy hash are upgraded
-- transparently on their next successful login; this query lists the
-- remaining ones (dormant accounts) so operators can decide whether to
-- force a password reset once a recovery flow exists.
-- =============================================
SET NOCOUNT ON;

SELECT
    Id,
    Email,
    IsActive,
    LastLoginAt,
    CreatedAt
FROM dbo.Users
WHERE PasswordHash NOT LIKE N'PBKDF2$%'
ORDER BY Id;
GO
