CREATE PROCEDURE [dbo].[sp_Organization_ListByUser]
    @UserId INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT o.[Id], o.[Name]
    FROM [dbo].[OrganizationMemberships] AS m
    INNER JOIN [dbo].[Organizations] AS o ON o.[Id] = m.[OrganizationId] AND o.[IsActive] = 1
    INNER JOIN [dbo].[Users] AS u ON u.[Id] = m.[UserId] AND u.[IsActive] = 1
    WHERE m.[UserId] = @UserId AND m.[IsActive] = 1
    ORDER BY o.[Name], o.[Id];
END;
