using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Identity;
using Modules.Organizations.Contracts;
using Modules.Organizations.Errors;
using Modules.Organizations.Features;
using Modules.Organizations.Persistence;
using Moq;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.OrganizationJobs;

public sealed class OrganizationJobPanelTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private readonly Mock<ICurrentUser> _current=new();
    private readonly Mock<IOrganizationRbacRepository> _permissions=new(MockBehavior.Strict);
    private readonly Mock<IOrganizationJobPanelRepository> _repository=new(MockBehavior.Strict);
    private OrganizationJobPanel Panel=>new(_current.Object,_permissions.Object,_repository.Object);
    private readonly Guid _id=Guid.NewGuid();
    public OrganizationJobPanelTests(){_current.SetupGet(x=>x.IsAuthenticated).Returns(true);_current.SetupGet(x=>x.UserId).Returns(7);}

    [Theory]
    [InlineData(0,20)]
    [InlineData(1_000_001,20)]
    [InlineData(1,0)]
    [InlineData(1,101)]
    public async Task InvalidPageNeverReadsRepository(int page,int size)
    {
        AssertFailure(await Panel.ListAsync(1,page,size,Token),"ORGANIZATION_JOBS_INVALID");
        Assert.Empty(_repository.Invocations);
    }

    [Fact]
    public async Task InvalidScopeAnonymousAndCorruptGrantNeverReadJobs()
    {
        AssertFailure(await Panel.ListAsync(0,1,20,Token),"ORGANIZATION_SCOPE_REQUIRED");
        _current.SetupGet(x=>x.IsAuthenticated).Returns(false);
        AssertFailure(await Panel.ListAsync(1,1,20,Token),CommonErrors.AuthRequired().Code);
        _current.SetupGet(x=>x.IsAuthenticated).Returns(true);
        Allow(OrganizationPermissionCodes.ManageJobs);
        AssertFailure(await Panel.ListAsync(1,1,20,Token),"ORGANIZATION_FORBIDDEN");
        Assert.Empty(_repository.Invocations);
    }

    [Fact]
    public async Task ListReadsOnlyCurrentActorAndExplicitOrganization()
    {
        _permissions.Setup(x=>x.PermissionsAsync(1,7,Token)).ReturnsAsync(Result<List<OrganizationPermissionDto>>.Failure(OrganizationErrors.Forbidden()));
        AssertFailure(await Panel.ListAsync(1,1,20,Token),"ORGANIZATION_FORBIDDEN");
        Allow(OrganizationPermissionCodes.ReadJobs);
        var expected=new OrganizationJobPage([Row()],2,20,21);
        _repository.Setup(x=>x.ListAsync(1,7,2,20,Token)).ReturnsAsync(Result<OrganizationJobPage>.Success(expected));
        var result=await Panel.ListAsync(1,2,20,Token);
        Assert.True(result.TryGetValue(out var value));Assert.Equal(expected,value);
        _repository.Setup(x=>x.ListAsync(1,7,2,20,Token)).ReturnsAsync(Result<OrganizationJobPage>.Failure(OrganizationErrors.NotAvailable()));
        AssertFailure(await Panel.ListAsync(1,2,20,Token),"ORGANIZATION_NOT_FOUND");
    }

    [Theory]
    [InlineData(OrganizationPermissionCodes.ReadJobs)]
    [InlineData(OrganizationPermissionCodes.ManageJobs)]
    [InlineData(OrganizationPermissionCodes.ReadRequests)]
    [InlineData(OrganizationPermissionCodes.ReadDocuments)]
    [InlineData(OrganizationPermissionCodes.WriteDocuments)]
    public async Task CancelNeedsAllPanelAndUnderlyingFeatureGrants(string missing)
    {
        Allow(new[]{OrganizationPermissionCodes.ReadJobs,OrganizationPermissionCodes.ManageJobs,
            OrganizationPermissionCodes.ReadRequests,OrganizationPermissionCodes.ReadDocuments,OrganizationPermissionCodes.WriteDocuments}.Where(code=>code!=missing).ToArray());
        Assert.True((await Panel.CancelPdfAsync(1,_id,Token)).IsFailure);
        Assert.Empty(_repository.Invocations);
    }

    [Fact]
    public async Task CancelPassesOwnerAndScopeToAtomicRepositoryAndPreservesResults()
    {
        Assert.True((await Panel.CancelPdfAsync(1,Guid.Empty,Token)).IsFailure);
        Allow(OrganizationPermissionCodes.ReadJobs,OrganizationPermissionCodes.ManageJobs,
            OrganizationPermissionCodes.ReadRequests,OrganizationPermissionCodes.ReadDocuments,OrganizationPermissionCodes.WriteDocuments);
        _repository.Setup(x=>x.CancelPdfAsync(1,7,_id,Token)).ReturnsAsync(Result.Success());
        Assert.True((await Panel.CancelPdfAsync(1,_id,Token)).IsSuccess);
        _repository.Setup(x=>x.CancelPdfAsync(1,7,_id,Token)).ReturnsAsync(Result.Failure(OrganizationJobErrors.Conflict()));
        Assert.True((await Panel.CancelPdfAsync(1,_id,Token)).TryGetError(out var error));Assert.Equal("ORGANIZATION_JOB_CONFLICT",error.Code);
    }

    [Fact]
    public async Task PreCanceledRequestsNeverAuthorizeOrReadJobs()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            Assert.True((await Panel.ListAsync(1,1,20,source.Token)).IsSuccess);
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            Assert.True((await Panel.CancelPdfAsync(1,_id,source.Token)).IsSuccess);
        });

        Assert.Empty(_permissions.Invocations);
        Assert.Empty(_repository.Invocations);
    }

    [Theory]
    [InlineData(1,1)]
    [InlineData(1_000_000,100)]
    public async Task InclusivePageBoundariesReachRepository(int page,int size)
    {
        Allow(OrganizationPermissionCodes.ReadJobs);
        var expected=new OrganizationJobPage([Row()],page,size,1);
        _repository.Setup(x=>x.ListAsync(1,7,page,size,Token)).ReturnsAsync(Result<OrganizationJobPage>.Success(expected));

        var result=await Panel.ListAsync(1,page,size,Token);

        Assert.True(result.TryGetValue(out var value));
        Assert.Equal(expected,value);
        _repository.Verify(x=>x.ListAsync(1,7,page,size,Token),Times.Once);
    }

    [Fact]
    public async Task ZeroActorNeverAuthorizesOrReadsJobs()
    {
        _current.SetupGet(x=>x.UserId).Returns(0);

        AssertFailure(await Panel.ListAsync(1,1,20,Token),CommonErrors.AuthRequired().Code);
        var cancel=await Panel.CancelPdfAsync(1,_id,Token);
        Assert.True(cancel.TryGetError(out var error));
        Assert.Equal(CommonErrors.AuthRequired().Code,error.Code);
        Assert.Empty(_permissions.Invocations);
        Assert.Empty(_repository.Invocations);
    }

    [Fact]
    public void JobErrorsUseFixedCodes()
    {
        Assert.Equal("ORGANIZATION_JOBS_INVALID",OrganizationJobErrors.Invalid().Code);
        Assert.Equal("ORGANIZATION_JOB_NOT_AVAILABLE",OrganizationJobErrors.NotAvailable().Code);
        Assert.Equal("ORGANIZATION_JOB_CONFLICT",OrganizationJobErrors.Conflict().Code);
    }
    private void Allow(params string[] codes)=>_permissions.Setup(x=>x.PermissionsAsync(1,7,Token)).ReturnsAsync(Result<List<OrganizationPermissionDto>>.Success(codes.Select(code=>new OrganizationPermissionDto(code)).ToList()));
    private OrganizationJobItem Row()=>new(_id,"pdf-report","pending","pdf",DateTimeOffset.UtcNow,DateTimeOffset.UtcNow.AddDays(1),false,true,false,null);
    private static void AssertFailure(Result<OrganizationJobPage> result,string code){Assert.True(result.TryGetError(out var error));Assert.Equal(code,error.Code);}
}
