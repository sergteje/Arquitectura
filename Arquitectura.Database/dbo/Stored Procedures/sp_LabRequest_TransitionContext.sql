CREATE PROCEDURE dbo.sp_LabRequest_TransitionContext
    @OrganizationId BIGINT,@ActorUserId INT,@RequestId BIGINT,@Operation NVARCHAR(MAX)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Status INT=0,@Payload NVARCHAR(MAX)=NULL,@Active BIT,@Permission VARCHAR(64);
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        IF @Active IS NULL OR @Active=0 OR NOT EXISTS(
            SELECT 1 FROM dbo.OrganizationMemberships m JOIN dbo.Users u ON u.Id=m.UserId
            WHERE m.OrganizationId=@OrganizationId AND m.UserId=@ActorUserId AND m.IsActive=1 AND u.IsActive=1
        ) SET @Status=1;
        IF @Status=0 AND (@RequestId IS NULL OR @RequestId<=0 OR @Operation IS NULL
            OR DATALENGTH(@Operation)<>2*LEN(@Operation)
            OR @Operation COLLATE Latin1_General_100_BIN2 NOT IN (N'approve',N'reject',N'execute')) SET @Status=4;
        IF @Status=0
        BEGIN
            SET @Permission=CASE WHEN @Operation COLLATE Latin1_General_100_BIN2=N'execute' THEN 'requests.execute' ELSE 'requests.approve' END;
            IF NOT EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId) WHERE PermissionCode='requests.read')
                OR NOT EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId) WHERE PermissionCode=@Permission)
                SET @Status=2;
        END;
        IF @Status=0
        BEGIN
            SET @Payload=(SELECT OrganizationId AS organizationId,RequestId AS requestId,CreatedByUserId AS createdByUserId,
                COALESCE(SubmittedByUserId,CASE WHEN State='submitted' THEN UpdatedByUserId END) AS submittedByUserId,
                State AS state,CONVERT(VARCHAR(16),CONVERT(BINARY(8),Version),2) AS version
                FROM dbo.LabRequests WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId
                FOR JSON PATH,INCLUDE_NULL_VALUES,WITHOUT_ARRAY_WRAPPER);
            IF @Payload IS NULL OR DATALENGTH(@Payload)=0 SET @Status=3;
        END;
        COMMIT TRANSACTION;
        SELECT @Status AS Status,@Payload AS Payload;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
