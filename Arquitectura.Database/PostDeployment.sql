-- SQLCMD entry point. Keep individual idempotent migrations separated by purpose.
:r .\dbo\PostDeployment\RevokeLegacyRefreshTokens.sql
:r .\dbo\PostDeployment\LabRequestWorkflowUpgrade.sql
