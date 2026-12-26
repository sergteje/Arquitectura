CREATE PROCEDURE [dbo].[sp_Organization_HasMembership]
    @UserId INT,
    @OrganizationId BIGINT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT CAST(CASE WHEN EXISTS (
        SELECT 1
        FROM [dbo].[OrganizationMemberships] AS m
        INNER JOIN [dbo].[Organizations] AS o ON o.[Id] = m.[OrganizationId] AND o.[IsActive] = 1
        INNER JOIN [dbo].[Users] AS u ON u.[Id] = m.[UserId] AND u.[IsActive] = 1
        WHERE m.[UserId] = @UserId AND m.[OrganizationId] = @OrganizationId AND m.[IsActive] = 1
    ) THEN 1 ELSE 0 END AS BIT);
END;
