CREATE TABLE dbo.OrganizationInvitations (
    OrganizationId BIGINT NOT NULL,
    InvitationId BIGINT IDENTITY (1,1) NOT NULL,
    IssuerUserId INT NOT NULL,
    -- Deliberately not a Users FK: issuing cannot confirm global account existence.
    -- The private snapshot prevents invitations to guessed future IDs from becoming valid.
    TargetUserId INT NOT NULL,
    TargetEligibleAtIssue BIT NOT NULL,
    TokenHash BINARY(32) NOT NULL,
    CreatedAtUtc DATETIME2 NOT NULL,
    ExpiresAtUtc DATETIME2 NOT NULL,
    ConsumedAtUtc DATETIME2 NULL,
    RevokedAtUtc DATETIME2 NULL,
    CONSTRAINT PK_OrganizationInvitations PRIMARY KEY (OrganizationId, InvitationId),
    CONSTRAINT UQ_OrganizationInvitations_Token UNIQUE (OrganizationId,TokenHash),
    CONSTRAINT FK_OrganizationInvitations_Issuer FOREIGN KEY (OrganizationId,IssuerUserId)
        REFERENCES dbo.OrganizationMemberships(OrganizationId,UserId),
    CONSTRAINT CK_OrganizationInvitations_Target CHECK (TargetUserId>0 AND TargetUserId<>IssuerUserId),
    CONSTRAINT CK_OrganizationInvitations_Expiry CHECK (ExpiresAtUtc>CreatedAtUtc),
    CONSTRAINT CK_OrganizationInvitations_OneOutcome CHECK (ConsumedAtUtc IS NULL OR RevokedAtUtc IS NULL)
);
