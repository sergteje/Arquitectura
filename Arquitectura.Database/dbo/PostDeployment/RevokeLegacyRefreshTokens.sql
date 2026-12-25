-- Invalidate legacy plaintext/verifier formats. Re-running publish preserves valid SHA-256 verifiers.
UPDATE dbo.Users
SET RefreshToken = NULL, RefreshTokenExpiresAt = NULL
WHERE RefreshToken IS NOT NULL
  AND (DATALENGTH(RefreshToken) <> 142
       OR LEFT(RefreshToken, 7) COLLATE Latin1_General_100_BIN2 <> N'sha256:'
       OR SUBSTRING(RefreshToken, 8, 64) COLLATE Latin1_General_100_BIN2 LIKE N'%[^0-9A-F]%');
GO
