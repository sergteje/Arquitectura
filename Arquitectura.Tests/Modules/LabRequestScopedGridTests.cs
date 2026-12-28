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
}
