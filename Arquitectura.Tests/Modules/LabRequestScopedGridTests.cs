using System.Text.Json;
using BuildingBlocks.Abstractions.Pagination;
using FluentAssertions;
using Moq;
using Modules.DataTable.Contracts;
using Modules.DataTable.Features.DataTable.Handlers;
using Modules.DataTable.Features.DataTable.Validators;
using Modules.DataTable.Infrastructure.Persistence.Scoped;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using Modules.DataTable.Scoped;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class LabRequestScopedGridTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly LabRequestGridAccess Own = new(101,12,LabRequestGridAccessMask.OwnRows);
    private static readonly LabRequestGridAccess Full = new(101,12,LabRequestGridAccessMask.AllRows|LabRequestGridAccessMask.Notes);
    private static DataTableColumnDefinitionDto Column(string key,string type,List<string> operators) =>
        new(key,key,null,type,null,null,true,1,null,null,null,null,true,true,true,true,true,true,false,null,operators,null,null);
    private static DataTableDefinitionDto Definition(bool notes=false) =>
        new("LabRequests","Requests",null,1,20,100,"comfortable",new(true,true,true,true,true,true,true),
            notes ? [Column("Id","string",["equals","in"]),Column("Subject","string",["contains"]),Column("Notes","string",["contains"])]
            : [Column("Id","string",["equals","in"]),Column("Subject","string",["contains"])]);
    private static JsonElement Json(string value) => JsonSerializer.Deserialize<JsonElement>(value);
    
    [Fact]
    public void ScopedProjection_ExposesOnlyReviewedCommonColumnsAndAuthorizedNotes()
    {
        string[] columns = ["Id", "Subject", "State", "CreatedAt", "UpdatedAt", "LineCount"];
        var ownWithNotes = LabRequestGridAccessMask.OwnRows | LabRequestGridAccessMask.Notes;
        var all = LabRequestGridAccessMask.AllRows;
        LabRequestGridAccessMask[] valid = [Own.Required, ownWithNotes, all, Full.Required];
        foreach (var mask in valid)
        {
            foreach (var column in columns)
            {
                LabRequestGridPolicy.IsColumnAllowed(mask, column).Should().BeTrue();
                LabRequestGridPolicy.IsColumnAllowed(mask, column.ToUpperInvariant()).Should().BeTrue();
            }

            LabRequestGridPolicy.IsColumnAllowed(mask, "").Should().BeFalse();
            LabRequestGridPolicy.IsColumnAllowed(mask, "Version").Should().BeFalse();
        }

        LabRequestGridPolicy.IsColumnAllowed(ownWithNotes, "notes").Should().BeTrue();
        LabRequestGridPolicy.IsColumnAllowed(all, "notes").Should().BeFalse();
    }

    [Fact]
    public void AccessDemand_NotesAndAllRowsAreIndependent()
    {
        var all = new LabRequestGridAccess(101, 12, LabRequestGridAccessMask.AllRows);
        var ownWithNotes = new LabRequestGridAccess(101, 12, LabRequestGridAccessMask.OwnRows | LabRequestGridAccessMask.Notes);
        Own.CanReadNotes.Should().BeFalse();
        Own.CanReadAllRows.Should().BeFalse();
        ownWithNotes.CanReadNotes.Should().BeTrue();
        ownWithNotes.CanReadAllRows.Should().BeFalse();
        all.CanReadNotes.Should().BeFalse();
        all.CanReadAllRows.Should().BeTrue();
        Full.CanReadNotes.Should().BeTrue();
        Full.CanReadAllRows.Should().BeTrue();
    }

    [Fact]
    public void AccessMaskIsOrthogonalAndNeverWidensPersistedDemand()
    {
        foreach(var current in Enumerable.Range(0,8))
        foreach(var required in Enumerable.Range(0,8))
        {
            var c=(LabRequestGridAccessMask)current;var r=(LabRequestGridAccessMask)required;
            var expected=new[]{1,2,5,6}.Contains(current)&&new[]{1,2,5,6}.Contains(required)
                && ((required&2)==0||(current&2)==2)&&((required&4)==0||(current&4)==4);
            LabRequestGridPolicy.Covers(c,r).Should().Be(expected);
        }
        LabRequestGridPolicy.IsColumnAllowed(LabRequestGridAccessMask.Notes,"Subject").Should().BeFalse();
        LabRequestGridPolicy.IsColumnAllowed(Own.Required,"Notes").Should().BeFalse();
        LabRequestGridPolicy.IsColumnAllowed(Full.Required,"Notes").Should().BeTrue();
        LabRequestGridPolicy.IsColumnAllowed(Full.Required,"CreatedByUserId").Should().BeFalse();
    }

    [Theory]
    [InlineData("9007199254740992",true)]
    [InlineData("9007199254740993",true)]
    [InlineData("9223372036854775807",true)]
    [InlineData("9223372036854775808",false)]
    [InlineData("01",false)]
    [InlineData("1 ",false)]
    [InlineData("+1",false)]
    [InlineData("0",false)]
    public void IdentityIsCanonicalPositiveInt64(string value,bool valid)
    {
        LabRequestGridQueryRules.IsCanonicalIdentity(value).Should().Be(valid);
        var request=new DataTableQueryRequestDto { Filters=[new(){Id="Id",Operator="equals",Value=JsonSerializer.SerializeToElement(value)}] };
        (LabRequestGridQueryRules.Validate(request,Definition(),Own) is null).Should().Be(valid);
    }

    [Fact]
    public void ProjectionRejectsHiddenDataAndPreservesAdjacentLargeIdentities()
    {
        var a=LabRequestGridDataProvider.NormalizeRow(new Dictionary<string,object>{{"Id",9007199254740992L},{"Subject","A"}},Definition(),Own.Required).ShouldSucceed();
        var b=LabRequestGridDataProvider.NormalizeRow(new Dictionary<string,object>{{"Id",9007199254740993L},{"Subject","B"}},Definition(),Own.Required).ShouldSucceed();
        a["Id"].Should().Be("9007199254740992"); b["Id"].Should().Be("9007199254740993");
        LabRequestGridDataProvider.NormalizeRow(new Dictionary<string,object>{{"Id",1L},{"Notes","hidden"}},Definition(),Own.Required).ShouldFail();
        LabRequestGridDataProvider.NormalizeRow(new Dictionary<string,object>{{"Id",1L},{"CreatedByUserId",12}},Definition(),Own.Required).ShouldFail();
        LabRequestGridDataProvider.NormalizeRow(new Dictionary<string,object>{{"Id",1L},{"Notes","allowed"}},Definition(true),Full.Required).ShouldSucceed();
    }

    [Fact]
    public void HiddenNotesCannotParticipateInAnyQueryShape()
    {
        var definition=Definition();
        var requests=new DataTableQueryRequestDto[]
        {
            new(){Sorting=[new(){Id="Notes"}]},
            new(){Filters=[new(){Id="Notes",Operator="contains",Value=Json("\"secret\"")}]},
            new(){FilterGroup=new(){Operator="or",Filters=[new(){Id="Notes",Operator="contains",Value=Json("\"secret\"")}]}},
            new(){GroupBy=["Notes"]},
            new(){GroupPath=[new(){Id="Notes",Value=Json("\"secret\"")}]},
        };
        foreach(var request in requests)LabRequestGridQueryRules.Validate(request,definition,Own).Should().NotBeNull();
        LabRequestGridQueryRules.Validate(new(){Filters=[new(){Id="Id",Operator="in",Value=Json("[9007199254740993]")}]},definition,Own).Should().NotBeNull();
        LabRequestGridQueryRules.Validate(new(){Filters=[new(){Id="Id",Operator="in",Value=Json("[\"9007199254740992\",\"9007199254740993\"]")}]},definition,Own).Should().BeNull();
    }

    [Fact]
    public async Task ScopedHandlerNeverFallsBackToGlobalWhenScopeOrTableIsInvalid()
    {
        var legacy=new Mock<IDataTableRepository>(MockBehavior.Strict);
        var registry=new Mock<IGridDataProviderRegistry>(MockBehavior.Strict);
        var repository=new Mock<ILabRequestGridRepository>(MockBehavior.Strict);
        var provider=new Mock<ILabRequestGridProvider>(MockBehavior.Strict);
        var scoped=new LabRequestGridService(repository.Object,provider.Object);
        var actor=new OrganizationGridDemand(101,12);
        var handler=new GetDataTableDefinitionQueryHandler(legacy.Object,registry.Object,scoped);
        (await handler.Handle(new("WeatherForecasts"){OrganizationScope=actor},Token)).ShouldFail();
        (await handler.Handle(new("LabRequests"){OrganizationScope=new(0,12)},Token)).ShouldFail();
        repository.Setup(x=>x.GetDefinitionAsync(101,12,null,Token)).ReturnsAsync(Result<LabRequestGridDefinition>.Success(new(Own,Definition())));
        (await handler.Handle(new("LabRequests"){OrganizationScope=actor},Token)).ShouldSucceed().Columns.Should().NotContain(x=>x.Key=="Notes");
        legacy.VerifyNoOtherCalls();registry.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ScopedSettingsRejectHiddenColumnsAndSharedOwnViewsBeforePersistence()
    {
        var repository=new Mock<ILabRequestGridRepository>(MockBehavior.Strict);
        var provider=new Mock<ILabRequestGridProvider>(MockBehavior.Strict);
        repository.Setup(x=>x.GetDefinitionAsync(101,12,null,Token)).ReturnsAsync(Result<LabRequestGridDefinition>.Success(new(Own,Definition())));
        var scoped=new LabRequestGridService(repository.Object,provider.Object);
        (await scoped.PreferencesAsync(101,12,"LabRequests",GridPreferenceOperation.Save,new()
        {
            Preferences=new(){Columns=[new(){Key="Notes",Order=1}]},
        },Token)).ShouldFail();
        (await scoped.ViewsAsync(101,12,"LabRequests",GridViewOperation.Create,null,new(){Name="private",Configuration=new(),IsShared=true},Token)).ShouldFail();
        (await scoped.ViewsAsync(101,12,"LabRequests",GridViewOperation.Create,null,new()
        {
            Name="hidden",Configuration=new(){Filters=[new(){Id="Notes",Operator="contains",Value=Json("\"secret\"")}]},
        },Token)).ShouldFail();
        repository.Verify(x=>x.GetDefinitionAsync(101,12,null,Token),Times.Exactly(3));
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task EveryScopedHandlerFailsClosedWhenTheDemandCannotBeServed()
    {
        var legacy=new Mock<IDataTableRepository>(MockBehavior.Strict);
        var registry=new Mock<IGridDataProviderRegistry>(MockBehavior.Strict);
        var bad=new OrganizationGridDemand(101,12);
        var invalid=new OrganizationGridDemand(0,12);
        var r=legacy.Object;var p=registry.Object;
        (await new GetDataTableDefinitionsQueryHandler(r,p).Handle(new(){OrganizationScope=invalid},Token)).ShouldFail();
        (await new GetDataTableDefinitionQueryHandler(r,p).Handle(new("LabRequests"){OrganizationScope=invalid},Token)).ShouldFail();
        (await new GetDataTableGridDataQueryHandler(r,p).Handle(new("LabRequests",new()){OrganizationScope=invalid},Token)).ShouldFail();
        (await new GetDataTablePreferencesQueryHandler(r,p).Handle(new("LabRequests",13){OrganizationScope=bad},Token)).ShouldFail();
        (await new SaveDataTablePreferencesCommandHandler(r,p).Handle(new("LabRequests",13,new()){OrganizationScope=bad},Token)).ShouldFail();
        (await new DeleteDataTablePreferencesCommandHandler(r,p).Handle(new("LabRequests",13){OrganizationScope=bad},Token)).ShouldFail();
        (await new GetDataTableViewsQueryHandler(r,p).Handle(new("LabRequests",13){OrganizationScope=bad},Token)).ShouldFail();
        (await new GetDataTableViewQueryHandler(r,p).Handle(new("LabRequests",13,1){OrganizationScope=bad},Token)).ShouldFail();
        (await new CreateDataTableViewCommandHandler(r,p).Handle(new("LabRequests",13,new()){OrganizationScope=bad},Token)).ShouldFail();
        (await new UpdateDataTableViewCommandHandler(r,p).Handle(new("LabRequests",13,1,new()){OrganizationScope=bad},Token)).ShouldFail();
        (await new DeleteDataTableViewCommandHandler(r,p).Handle(new("LabRequests",13,1){OrganizationScope=bad},Token)).ShouldFail();
        (await new SetDefaultDataTableViewCommandHandler(r,p).Handle(new("LabRequests",13,1){OrganizationScope=bad},Token)).ShouldFail();
        legacy.VerifyNoOtherCalls();registry.VerifyNoOtherCalls();
    }

    [Fact]
    public void ScopedQueryRequiresTrustedProjectionAndCanonicalNestedIdentities()
    {
        LabRequestGridQueryRules.Validate(new(),Definition(true),Own).Should().NotBeNull();
        LabRequestGridQueryRules.Validate(new(),Definition(),Own with {OrganizationId=0}).Should().NotBeNull();
        LabRequestGridQueryRules.Validate(new(){GroupPath=[new(){Id="Id",Value=Json("\"9007199254740993\"")}]},Definition(),Own).Should().BeNull();
        LabRequestGridQueryRules.Validate(new(){GroupPath=[new(){Id="Id",Value=Json("\"01\"")}]},Definition(),Own).Should().NotBeNull();
        LabRequestGridQueryRules.Validate(new(){FilterGroup=new(){Operator="and",Groups=[
            new(){Operator="or",Filters=[new(){Id="Id",Operator="equals",Value=Json("\"9007199254740993\"")}]}
        ]}},Definition(),Own).Should().BeNull();
        LabRequestGridQueryRules.Validate(new(){FilterGroup=new(){Operator="and",Groups=[
            new(){Operator="or",Filters=[new(){Id="Id",Operator="equals",Value=Json("\"+1\"")}]}
        ]}},Definition(),Own).Should().NotBeNull();
    }

    [Fact]
    public async Task StoredConfigurationIsRevalidatedBeforeResponse()
    {
        var repository=new Mock<ILabRequestGridRepository>(MockBehavior.Strict);
        var provider=new Mock<ILabRequestGridProvider>(MockBehavior.Strict);
        repository.Setup(x=>x.GetDefinitionAsync(101,12,null,Token)).ReturnsAsync(Result<LabRequestGridDefinition>.Success(new(Own,Definition())));
        repository.Setup(x=>x.PreferencesAsync(Own,GridPreferenceOperation.Get,null,Token)).ReturnsAsync(
            Result<DataTablePreferencesResponseDto>.Success(new(){Revision=1,Preferences=new(){Columns=[new(){Key="Notes",Order=1}]}}));
        repository.Setup(x=>x.ViewsAsync(Own,GridViewOperation.List,null,null,Token)).ReturnsAsync(
            Result<List<DataTableViewDto>>.Success([new(1,"LabRequests","invalid",null,new(){Sorting=[new(){Id="Notes"}]},false,false,true,null,null)]));
        var scoped=new LabRequestGridService(repository.Object,provider.Object);
        (await scoped.PreferencesAsync(101,12,"LabRequests",GridPreferenceOperation.Get,null,Token)).ShouldFail();
        (await scoped.ViewsAsync(101,12,"LabRequests",GridViewOperation.List,null,null,Token)).ShouldFail();
    }
    [Fact]
    public void DefinitionAwareQueryRejectsMixedVisibleAndHiddenColumns()
    {
        DataTableQueryRules.Validate(new(), Definition(), Own.Required).Should().BeNull();
        (DataTableQueryRules.Validate(new(), Definition(true), Own.Required)?.Code)
            .Should().Be("TABLE_NOT_FOUND");
        DataTableQueryRules.Validate(new(), Definition(true), Full.Required).Should().BeNull();
    }
    [Fact]
    public async Task ScopedHandlers_PreserveDefinitionAndDataForExactActorAndToken()
    {
        var legacy = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var registry = new Mock<IGridDataProviderRegistry>(MockBehavior.Strict);
        var repository = new Mock<ILabRequestGridRepository>(MockBehavior.Strict);
        var provider = new Mock<ILabRequestGridProvider>(MockBehavior.Strict);
        var definition = Definition() with { Description = "Scoped only", DefinitionVersion = 3 };
        var request = new DataTableQueryRequestDto { Page = 2, PageSize = 10 };
        var page = PaginatedResponse<Dictionary<string, object>>.Create([new() { ["Id"] = "9007199254740993" }], 2, 10, 11);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var token = cts.Token;
        repository.Setup(x => x.GetDefinitionAsync(101,12,null,token))
            .ReturnsAsync(Result<LabRequestGridDefinition>.Success(new(Own,definition)));
        provider.Setup(x => x.ExecuteAsync(Own,request,definition,token))
            .ReturnsAsync(Result<PaginatedResponse<Dictionary<string, object>>>.Success(page));
        var scoped = new LabRequestGridService(repository.Object,provider.Object);
        var list = new GetDataTableDefinitionsQueryHandler(legacy.Object,registry.Object,scoped);
        var single = new GetDataTableDefinitionQueryHandler(legacy.Object,registry.Object,scoped);
        var data = new GetDataTableGridDataQueryHandler(legacy.Object,registry.Object,scoped);
        var demand = new OrganizationGridDemand(101,12);

        (await list.Handle(new(){OrganizationScope=demand},token)).ShouldSucceed().Should().Equal(
            new DataTableDefinitionSummaryDto("LabRequests","Requests","Scoped only",3));
        (await single.Handle(new("LabRequests"){OrganizationScope=demand},token)).ShouldSucceed().Should().BeSameAs(definition);
        (await data.Handle(new("LabRequests",request){OrganizationScope=demand},token)).ShouldSucceed().Should().BeEquivalentTo(page);

        foreach (var bad in new OrganizationGridDemand[] { new(0,12), new(101,0), new(101,-1) })
        {
            (await list.Handle(new(){OrganizationScope=bad},token)).ShouldFail().Error.Code.Should().Be("ORGANIZATION_FORBIDDEN");
            (await single.Handle(new("LabRequests"){OrganizationScope=bad},token)).ShouldFail().Error.Code.Should().Be("ORGANIZATION_FORBIDDEN");
            (await data.Handle(new("LabRequests",request){OrganizationScope=bad},token)).ShouldFail().Error.Code.Should().Be("ORGANIZATION_FORBIDDEN");
        }
        repository.Verify(x => x.GetDefinitionAsync(101,12,null,token),Times.Exactly(3));
        provider.Verify(x => x.ExecuteAsync(Own,request,definition,token),Times.Once);
        repository.VerifyNoOtherCalls(); provider.VerifyNoOtherCalls();
        legacy.VerifyNoOtherCalls(); registry.VerifyNoOtherCalls();
    }
    [Theory]
    [InlineData(0L, 12, 12, true)]
    [InlineData(-1L, 12, 12, true)]
    [InlineData(101L, 0, 0, true)]
    [InlineData(101L, -1, -1, true)]
    [InlineData(101L, 12, 13, true)]
    [InlineData(101L, 12, 12, false)]
    public async Task AllSettingsHandlers_RejectInvalidOrUnservedScopeBeforeAnyPersistence(
        long organizationId, int actor, int requestUser, bool configured)
    {
        var legacy = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var registry = new Mock<IGridDataProviderRegistry>(MockBehavior.Strict);
        var repository = new Mock<ILabRequestGridRepository>(MockBehavior.Strict);
        var provider = new Mock<ILabRequestGridProvider>(MockBehavior.Strict);
        LabRequestGridService? scoped = configured ? new(repository.Object, provider.Object) : null;
        var demand = new OrganizationGridDemand(organizationId, actor);
        var r = legacy.Object;
        var p = registry.Object;
        var payload = new SaveDataTablePreferencesRequestDto { Preferences = new() };
        var viewPayload = new SaveDataTableViewRequestDto { Name = "Private view", Configuration = new() };
        (await new GetDataTablePreferencesQueryHandler(r, p, scoped).Handle(new("LabRequests", requestUser) { OrganizationScope = demand }, Token))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_FORBIDDEN");
        (await new SaveDataTablePreferencesCommandHandler(r, p, scoped).Handle(new("LabRequests", requestUser, payload) { OrganizationScope = demand }, Token))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_FORBIDDEN");
        (await new DeleteDataTablePreferencesCommandHandler(r, p, scoped).Handle(new("LabRequests", requestUser) { OrganizationScope = demand }, Token))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_FORBIDDEN");
        (await new GetDataTableViewsQueryHandler(r, p, scoped).Handle(new("LabRequests", requestUser) { OrganizationScope = demand }, Token))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_FORBIDDEN");
        (await new GetDataTableViewQueryHandler(r, p, scoped).Handle(new("LabRequests", requestUser, 5) { OrganizationScope = demand }, Token))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_FORBIDDEN");
        (await new CreateDataTableViewCommandHandler(r, p, scoped).Handle(new("LabRequests", requestUser, viewPayload) { OrganizationScope = demand }, Token))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_FORBIDDEN");
        (await new UpdateDataTableViewCommandHandler(r, p, scoped).Handle(new("LabRequests", requestUser, 5, viewPayload) { OrganizationScope = demand }, Token))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_FORBIDDEN");
        (await new DeleteDataTableViewCommandHandler(r, p, scoped).Handle(new("LabRequests", requestUser, 5) { OrganizationScope = demand }, Token))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_FORBIDDEN");
        (await new SetDefaultDataTableViewCommandHandler(r, p, scoped).Handle(new("LabRequests", requestUser, 5) { OrganizationScope = demand }, Token))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_FORBIDDEN");
        legacy.VerifyNoOtherCalls();
        registry.VerifyNoOtherCalls();
        repository.VerifyNoOtherCalls();
        provider.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ScopedPreferencesHandlers_PreserveExactActorRevisionPayloadOperationAndToken()
    {
        var legacy = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var registry = new Mock<IGridDataProviderRegistry>(MockBehavior.Strict);
        var repository = new Mock<ILabRequestGridRepository>(MockBehavior.Strict);
        var provider = new Mock<ILabRequestGridProvider>(MockBehavior.Strict);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var token = cts.Token;
        var preferences = new DataTablePreferencesDto { Columns = [new() { Key = "Subject", Order = 1, Pinned = "right" }] };
        var previous = new DataTablePreferencesResponseDto { Revision = 7, Preferences = preferences };
        var saved = new DataTablePreferencesResponseDto { Revision = 8, Preferences = preferences };
        var payload = new SaveDataTablePreferencesRequestDto { ExpectedRevision = 7, Preferences = preferences };
        repository.Setup(x => x.GetDefinitionAsync(101, 12, null, token))
            .ReturnsAsync(Result<LabRequestGridDefinition>.Success(new(Own, Definition())));
        repository.Setup(x => x.PreferencesAsync(Own, GridPreferenceOperation.Get, null, token))
            .ReturnsAsync(Result<DataTablePreferencesResponseDto>.Success(previous));
        repository.Setup(x => x.PreferencesAsync(Own, GridPreferenceOperation.Save, payload, token))
            .ReturnsAsync(Result<DataTablePreferencesResponseDto>.Success(saved));
        repository.Setup(x => x.PreferencesAsync(Own, GridPreferenceOperation.Delete, null, token))
            .ReturnsAsync(Result<DataTablePreferencesResponseDto>.Success(new()));
        var scoped = new LabRequestGridService(repository.Object, provider.Object);
        var demand = new OrganizationGridDemand(101, 12);
        var r = legacy.Object;
        var p = registry.Object;
        (await new GetDataTablePreferencesQueryHandler(r, p, scoped).Handle(new("LabRequests", 12) { OrganizationScope = demand }, token))
            .ShouldSucceed().Should().BeSameAs(previous);
        (await new SaveDataTablePreferencesCommandHandler(r, p, scoped).Handle(new("LabRequests", 12, payload) { OrganizationScope = demand }, token))
            .ShouldSucceed().Should().BeSameAs(saved);
        (await new DeleteDataTablePreferencesCommandHandler(r, p, scoped).Handle(new("LabRequests", 12) { OrganizationScope = demand }, token))
            .ShouldSucceed();
        repository.Verify(x => x.GetDefinitionAsync(101, 12, null, token), Times.Exactly(3));
        repository.Verify(x => x.PreferencesAsync(Own, GridPreferenceOperation.Get, null, token), Times.Once);
        repository.Verify(x => x.PreferencesAsync(Own, GridPreferenceOperation.Save, payload, token), Times.Once);
        repository.Verify(x => x.PreferencesAsync(Own, GridPreferenceOperation.Delete, null, token), Times.Once);
        repository.VerifyNoOtherCalls();
        legacy.VerifyNoOtherCalls();
        registry.VerifyNoOtherCalls();
        provider.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ScopedViewHandlers_PreserveExactActorPayloadOperationIdAndToken()
    {
        var legacy = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var registry = new Mock<IGridDataProviderRegistry>(MockBehavior.Strict);
        var repository = new Mock<ILabRequestGridRepository>(MockBehavior.Strict);
        var provider = new Mock<ILabRequestGridProvider>(MockBehavior.Strict);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var token = cts.Token;
        var configuration = new DataTableViewConfigurationDto { Columns = [new() { Key = "Subject", Order = 1 }] };
        var view = new DataTableViewDto(5, "LabRequests", "Private view", null, configuration, false, false, true, null, null);
        var updated = view with { Name = "Updated view" };
        var marked = updated with { IsDefault = true };
        var other = view with { Id = 7, Name = "Another view" };
        var create = new SaveDataTableViewRequestDto { Name = view.Name, Configuration = configuration };
        var update = new SaveDataTableViewRequestDto { Name = updated.Name, Configuration = configuration };
        repository.Setup(x => x.GetDefinitionAsync(101, 12, null, token))
            .ReturnsAsync(Result<LabRequestGridDefinition>.Success(new(Own, Definition())));
        repository.Setup(x => x.ViewsAsync(Own, GridViewOperation.List, null, null, token))
            .ReturnsAsync(Result<List<DataTableViewDto>>.Success([view, other]));
        repository.Setup(x => x.ViewsAsync(Own, GridViewOperation.Get, 5, null, token))
            .ReturnsAsync(Result<List<DataTableViewDto>>.Success([view]));
        repository.Setup(x => x.ViewsAsync(Own, GridViewOperation.Create, null, create, token))
            .ReturnsAsync(Result<List<DataTableViewDto>>.Success([view]));
        repository.Setup(x => x.ViewsAsync(Own, GridViewOperation.Update, 5, update, token))
            .ReturnsAsync(Result<List<DataTableViewDto>>.Success([updated]));
        repository.Setup(x => x.ViewsAsync(Own, GridViewOperation.Default, 5, null, token))
            .ReturnsAsync(Result<List<DataTableViewDto>>.Success([marked]));
        repository.Setup(x => x.ViewsAsync(Own, GridViewOperation.Delete, 5, null, token))
            .ReturnsAsync(Result<List<DataTableViewDto>>.Success([]));
        var scoped = new LabRequestGridService(repository.Object, provider.Object);
        var demand = new OrganizationGridDemand(101, 12);
        var r = legacy.Object;
        var p = registry.Object;
        (await new GetDataTableViewsQueryHandler(r, p, scoped).Handle(new("LabRequests", 12) { OrganizationScope = demand }, token))
            .ShouldSucceed().Should().Equal(view, other);
        (await new GetDataTableViewQueryHandler(r, p, scoped).Handle(new("LabRequests", 12, 5) { OrganizationScope = demand }, token))
            .ShouldSucceed().Should().BeSameAs(view);
        (await new CreateDataTableViewCommandHandler(r, p, scoped).Handle(new("LabRequests", 12, create) { OrganizationScope = demand }, token))
            .ShouldSucceed().Should().BeSameAs(view);
        (await new UpdateDataTableViewCommandHandler(r, p, scoped).Handle(new("LabRequests", 12, 5, update) { OrganizationScope = demand }, token))
            .ShouldSucceed().Should().BeSameAs(updated);
        (await new SetDefaultDataTableViewCommandHandler(r, p, scoped).Handle(new("LabRequests", 12, 5) { OrganizationScope = demand }, token))
            .ShouldSucceed().Should().BeSameAs(marked);
        (await new DeleteDataTableViewCommandHandler(r, p, scoped).Handle(new("LabRequests", 12, 5) { OrganizationScope = demand }, token))
            .ShouldSucceed();
        repository.Verify(x => x.GetDefinitionAsync(101, 12, null, token), Times.Exactly(6));
        repository.Verify(x => x.ViewsAsync(Own, GridViewOperation.List, null, null, token), Times.Once);
        repository.Verify(x => x.ViewsAsync(Own, GridViewOperation.Get, 5, null, token), Times.Once);
        repository.Verify(x => x.ViewsAsync(Own, GridViewOperation.Create, null, create, token), Times.Once);
        repository.Verify(x => x.ViewsAsync(Own, GridViewOperation.Update, 5, update, token), Times.Once);
        repository.Verify(x => x.ViewsAsync(Own, GridViewOperation.Default, 5, null, token), Times.Once);
        repository.Verify(x => x.ViewsAsync(Own, GridViewOperation.Delete, 5, null, token), Times.Once);
        repository.VerifyNoOtherCalls();
        legacy.VerifyNoOtherCalls();
        registry.VerifyNoOtherCalls();
        provider.VerifyNoOtherCalls();
    }

    [Fact]
    public void QueryRequiresPositiveActorAndRejectsMixedUnauthorizedProjection()
    {
        (LabRequestGridQueryRules.Validate(new(), Definition(), Own with { ActorUserId = 0 })?.Code)
            .Should().Be("ORGANIZATION_FORBIDDEN");
        (LabRequestGridQueryRules.Validate(new(), Definition(true), Own)?.Code)
            .Should().Be("ORGANIZATION_FORBIDDEN");
        LabRequestGridQueryRules.Validate(new(), Definition(true), Full).Should().BeNull();
    }

    [Fact]
    public void QuerySubjectFiltersAndMixedBigIntValuesKeepTheirOwnValidationContract()
    {
        var subject = new DataTableFilterDto { Id = "Subject", Operator = "contains", Value = Json("\"request\"") };
        var valid = new DataTableFilterDto { Id = "Id", Operator = "in", Value = Json("[\"9007199254740992\",\"9007199254740993\"]") };
        var invalid = new DataTableFilterDto { Id = "Id", Operator = "in", Value = Json("[\"9007199254740993\",\"01\"]") };
        var expected = global::Modules.DataTable.Errors.DataTableErrors.InvalidFilterValue("Id");
        LabRequestGridQueryRules.Validate(new() { Filters = [subject, valid] }, Definition(), Own).Should().BeNull();
        var mixed = LabRequestGridQueryRules.Validate(new() { Filters = [subject, invalid] }, Definition(), Own);
        (mixed?.Code).Should().Be(expected.Code);
        (mixed?.Message).Should().Be(expected.Message);
        var single = LabRequestGridQueryRules.Validate(new() { Filters = [new() { Id = "Id", Operator = "equals", Value = Json("\"01\"") }] }, Definition(), Own);
        (single?.Message).Should().Be(expected.Message);
        var group = LabRequestGridQueryRules.Validate(new() { GroupPath = [new() { Id = "Id", Value = Json("\"01\"") }] }, Definition(), Own);
        (group?.Message).Should().Be(expected.Message);
    }

    [Fact]
    public void QueryRejectsInvalidShapeBeforeIdentityValidation()
    {
        var invalid = new DataTableQueryRequestDto { Page = 0, Filters = [new() { Id = "Id", Operator = "equals", Value = Json("\"01\"") }] };
        (LabRequestGridQueryRules.Validate(invalid, Definition(), Own)?.Code).Should().Be("INVALID_TABLE_REQUEST");
        // JSON can contain null items even though the typed filter list is non-nullable.
        var malformed = JsonSerializer.Deserialize<DataTableQueryRequestDto>("""{"Filters":[null]}""")!;
        (LabRequestGridQueryRules.Validate(malformed, Definition(), Own)?.Code).Should().Be("INVALID_TABLE_REQUEST");
    }

    [Theory]
    [InlineData(0L, 12)]
    [InlineData(-1L, 12)]
    [InlineData(101L, 0)]
    [InlineData(101L, -1)]
    public async Task ServiceDefinitionRejectsNonPositiveScopeBeforeRepository(long organizationId, int actor)
    {
        var repository = new Mock<ILabRequestGridRepository>(MockBehavior.Strict);
        var provider = new Mock<ILabRequestGridProvider>(MockBehavior.Strict);
        var scoped = new LabRequestGridService(repository.Object, provider.Object);
        (await scoped.DefinitionAsync(organizationId, actor, "LabRequests", Token))
            .ShouldFail().Code.Should().Be("TABLE_NOT_FOUND");
        repository.VerifyNoOtherCalls();
        provider.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ServicePreferencesSaveValidatesEnvelopeAndAcceptsFirstRevision()
    {
        var repository = new Mock<ILabRequestGridRepository>(MockBehavior.Strict);
        var provider = new Mock<ILabRequestGridProvider>(MockBehavior.Strict);
        repository.Setup(x => x.GetDefinitionAsync(101, 12, null, Token))
            .ReturnsAsync(Result<LabRequestGridDefinition>.Success(new(Own, Definition())));
        var scoped = new LabRequestGridService(repository.Object, provider.Object);
        var preferences = new DataTablePreferencesDto { Columns = [new() { Key = "Subject", Order = 1 }] };
        SaveDataTablePreferencesRequestDto?[] invalid =
        [
            null,
            new() { SchemaVersion = 2, ExpectedRevision = 0, Preferences = preferences },
            new() { ExpectedRevision = -1, Preferences = preferences },
        ];
        foreach (var request in invalid)
            (await scoped.PreferencesAsync(101, 12, "LabRequests", GridPreferenceOperation.Save, request, Token))
                .ShouldFail().Code.Should().Be("INVALID_PREFERENCES");

        var firstSave = new SaveDataTablePreferencesRequestDto { ExpectedRevision = 0, Preferences = preferences };
        var saved = new DataTablePreferencesResponseDto { Revision = 1, Preferences = preferences };
        repository.Setup(x => x.PreferencesAsync(Own, GridPreferenceOperation.Save, firstSave, Token))
            .ReturnsAsync(Result<DataTablePreferencesResponseDto>.Success(saved));
        (await scoped.PreferencesAsync(101, 12, "LabRequests", GridPreferenceOperation.Save, firstSave, Token))
            .ShouldSucceed().Should().BeSameAs(saved);
        repository.Verify(x => x.GetDefinitionAsync(101, 12, null, Token), Times.Exactly(4));
        repository.Verify(x => x.PreferencesAsync(Own, GridPreferenceOperation.Save, firstSave, Token), Times.Once);
        repository.VerifyNoOtherCalls();
        provider.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(2, 1)]
    [InlineData(1, -1)]
    public async Task ServicePreferencesRejectsInvalidStoredEnvelope(int schema, int revision)
    {
        var repository = new Mock<ILabRequestGridRepository>(MockBehavior.Strict);
        var provider = new Mock<ILabRequestGridProvider>(MockBehavior.Strict);
        repository.Setup(x => x.GetDefinitionAsync(101, 12, null, Token))
            .ReturnsAsync(Result<LabRequestGridDefinition>.Success(new(Own, Definition())));
        repository.Setup(x => x.PreferencesAsync(Own, GridPreferenceOperation.Get, null, Token))
            .ReturnsAsync(Result<DataTablePreferencesResponseDto>.Success(new()
            {
                SchemaVersion = schema, Revision = revision,
                Preferences = new() { Columns = [new() { Key = "Subject", Order = 1 }] }
            }));
        var scoped = new LabRequestGridService(repository.Object, provider.Object);
        (await scoped.PreferencesAsync(101, 12, "LabRequests", GridPreferenceOperation.Get, null, Token))
            .ShouldFail().Code.Should().Be("GRID_PRIVATE_PROJECTION_INVALID");
        repository.Verify(x => x.GetDefinitionAsync(101, 12, null, Token), Times.Once);
        repository.Verify(x => x.PreferencesAsync(Own, GridPreferenceOperation.Get, null, Token), Times.Once);
        repository.VerifyNoOtherCalls();
        provider.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ServiceViewValidatesNameDescriptionAndNullableConfigurationBeforeWrite()
    {
        var repository = new Mock<ILabRequestGridRepository>(MockBehavior.Strict);
        var provider = new Mock<ILabRequestGridProvider>(MockBehavior.Strict);
        repository.Setup(x => x.GetDefinitionAsync(101, 12, null, Token))
            .ReturnsAsync(Result<LabRequestGridDefinition>.Success(new(Own, Definition())));
        var scoped = new LabRequestGridService(repository.Object, provider.Object);
        SaveDataTableViewRequestDto?[] invalid =
        [
            null,
            new() { Name = "valid name", Configuration = null },
            new() { Name = " ", Configuration = new() },
            new() { Name = new string('n', 101), Configuration = new() },
            new() { Name = "valid name", Description = new string('d', 501), Configuration = new() }
        ];
        foreach (var request in invalid)
            (await scoped.ViewsAsync(101, 12, "LabRequests", GridViewOperation.Create, null, request, Token))
                .ShouldFail().Code.Should().Be("INVALID_VIEW_CONFIGURATION");
        var maximum = new SaveDataTableViewRequestDto
        {
            Name = new string('n', 100), Description = new string('d', 500), Configuration = new()
        };
        var saved = new DataTableViewDto(5, "LabRequests", maximum.Name, maximum.Description, maximum.Configuration!, false, false, true, null, null);
        repository.Setup(x => x.ViewsAsync(Own, GridViewOperation.Update, 5, maximum, Token))
            .ReturnsAsync(Result<List<DataTableViewDto>>.Success([saved]));
        (await scoped.ViewsAsync(101, 12, "LabRequests", GridViewOperation.Update, 5, maximum, Token))
            .ShouldSucceed().Should().Equal(saved);
        repository.Verify(x => x.GetDefinitionAsync(101, 12, null, Token), Times.Exactly(6));
        repository.Verify(x => x.ViewsAsync(Own, GridViewOperation.Update, 5, maximum, Token), Times.Once);
        repository.VerifyNoOtherCalls();
        provider.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ServiceViewRejectsNonCanonicalOrMalformedFiltersBeforePersistence()
    {
        var repository = new Mock<ILabRequestGridRepository>(MockBehavior.Strict);
        var provider = new Mock<ILabRequestGridProvider>(MockBehavior.Strict);
        repository.Setup(x => x.GetDefinitionAsync(101, 12, null, Token))
            .ReturnsAsync(Result<LabRequestGridDefinition>.Success(new(Own, Definition())));
        var scoped = new LabRequestGridService(repository.Object, provider.Object);
        var invalid = new DataTableFilterDto { Id = "Id", Operator = "equals", Value = Json("\"01\"") };
        DataTableViewConfigurationDto[] invalidConfigurations =
        [
            new() { Filters = [invalid] },
            new() { FilterGroup = new() { Operator = "and", Filters = [invalid] } },
            JsonSerializer.Deserialize<DataTableViewConfigurationDto>("""{"Filters":[null]}""")!
        ];
        foreach (var configuration in invalidConfigurations)
            (await scoped.ViewsAsync(101, 12, "LabRequests", GridViewOperation.Create, null,
                new() { Name = "My view", Configuration = configuration }, Token))
                .ShouldFail().Code.Should().Be("INVALID_VIEW_CONFIGURATION");

        var valid = new SaveDataTableViewRequestDto
        {
            Name = "Canonical view", Configuration = new()
            {
                Filters = [new() { Id = "Id", Operator = "equals", Value = Json("\"9007199254740993\"") }]
            }
        };
        var saved = new DataTableViewDto(5, "LabRequests", valid.Name, null, valid.Configuration!, false, false, true, null, null);
        repository.Setup(x => x.ViewsAsync(Own, GridViewOperation.Create, null, valid, Token))
            .ReturnsAsync(Result<List<DataTableViewDto>>.Success([saved]));
        (await scoped.ViewsAsync(101, 12, "LabRequests", GridViewOperation.Create, null, valid, Token))
            .ShouldSucceed().Should().Equal(saved);
        repository.Verify(x => x.GetDefinitionAsync(101, 12, null, Token), Times.Exactly(4));
        repository.Verify(x => x.ViewsAsync(Own, GridViewOperation.Create, null, valid, Token), Times.Once);
        repository.VerifyNoOtherCalls();
        provider.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ServiceViewRejectsNonCanonicalStoredFiltersBeforeReturningProjection()
    {
        var repository = new Mock<ILabRequestGridRepository>(MockBehavior.Strict);
        var provider = new Mock<ILabRequestGridProvider>(MockBehavior.Strict);
        repository.Setup(x => x.GetDefinitionAsync(101, 12, null, Token))
            .ReturnsAsync(Result<LabRequestGridDefinition>.Success(new(Own, Definition())));
        var invalid = new DataTableViewDto(5, "LabRequests", "Invalid stored identity", null,
            new() { Filters = [new() { Id = "Id", Operator = "equals", Value = Json("\"01\"") }] },
            false, false, true, null, null);
        repository.Setup(x => x.ViewsAsync(Own, GridViewOperation.List, null, null, Token))
            .ReturnsAsync(Result<List<DataTableViewDto>>.Success([invalid]));
        var scoped = new LabRequestGridService(repository.Object, provider.Object);
        (await scoped.ViewsAsync(101, 12, "LabRequests", GridViewOperation.List, null, null, Token))
            .ShouldFail().Code.Should().Be("GRID_PRIVATE_PROJECTION_INVALID");
        repository.Verify(x => x.GetDefinitionAsync(101, 12, null, Token), Times.Once);
        repository.Verify(x => x.ViewsAsync(Own, GridViewOperation.List, null, null, Token), Times.Once);
        repository.VerifyNoOtherCalls();
        provider.VerifyNoOtherCalls();
    }

}
