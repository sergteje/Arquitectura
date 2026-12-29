using System.Data;
using System.Data.Common;
using System.Text.Json;
using BuildingBlocks.Abstractions.Persistence;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Infrastructure.Persistence;
using Modules.DataTable.Infrastructure.Persistence.Scoped;
using Modules.DataTable.Infrastructure.Persistence.Providers;
using Modules.DataTable.Persistence;
using Modules.DataTable.Scoped;
using Moq;
using Moq.Protected;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Persistence;

public sealed class LabRequestGridRepositoryTests
{
    private static CancellationToken Token=>TestContext.Current.CancellationToken;
    private static readonly LabRequestGridAccess Scope=new(101,12,LabRequestGridAccessMask.OwnRows);
    private static readonly Guid Id=Guid.Parse("6df66d9c-9a0a-4a2d-baa5-554f868d8412");
    
    [Theory]
    [InlineData(1,"ORGANIZATION_NOT_FOUND")]
    [InlineData(2,"ORGANIZATION_FORBIDDEN")]
    [InlineData(3,"TABLE_NOT_FOUND")]
    [InlineData(99,"GRID_PRIVATE_PROJECTION_INVALID")]
    public async Task DefinitionMapsExpectedSqlStatuses(int status,string code)
    {
        using var fixture=new Fixture([DefinitionStatus(status,0)]);
        (await fixture.Repo.GetDefinitionAsync(101,12,null,Token)).ShouldFail().Code.Should().Be(code);
    }
    
    [Fact]
    public async Task DefinitionAndProviderMapExactProjectionAndSqlDemand()
    {
        using var fixture=new Fixture([DefinitionStatus(0,1),Definition(),Columns("Id","Subject")],
            [Status(0),Table([("Id",typeof(long)),("Subject",typeof(string))],[9007199254740993L,"Neutral"]),Table([("TotalCount",typeof(long))],[1L])]);
        var scoped=(await fixture.Repo.GetDefinitionAsync(101,12,null,Token)).ShouldSucceed();
        scoped.Access.Should().Be(Scope);scoped.Definition.Columns.Select(x=>x.Key).Should().Equal("Id","Subject");
        var page=(await fixture.Provider.ExecuteAsync(Scope,new(),scoped.Definition,Token)).ShouldSucceed();
        page.Items.Single()["Id"].Should().Be("9007199254740993");
        fixture.Commands[1].CommandText.Should().Be("dbo.sp_LabRequest_GridData");
        fixture.Commands[1].Parameters["ActorUserId"].Value.Should().Be(12);
        fixture.Commands[1].Parameters["OrganizationId"].Value.Should().Be(101L);
        fixture.Commands[1].Parameters["RequiredAccessMask"].Value.Should().Be((byte)1);
    }

    [Theory]
    [InlineData(0,0)]
    [InlineData(0,6)]
    [InlineData(0,1)]
    public async Task DefinitionRejectsWrongMaskOrUnexpectedHiddenColumn(int status,byte mask)
    {
        using var fixture=new Fixture([DefinitionStatus(status,mask),Definition(),Columns("Id","Notes")]);
        (await fixture.Repo.GetDefinitionAsync(101,12,LabRequestGridAccessMask.OwnRows,Token)).ShouldFail();
    }

    [Fact]
    public async Task PreferenceOperationsMapRowsAndConflicts()
    {
        using var fixture=new Fixture([Status(0),EmptyPreference()],
            [Status(0),Preference("""{"columns":[],"sorting":[],"density":"comfortable","pageSize":20}""")],
            [PreferenceOutcome(0,2)], [PreferenceOutcome(4,2)],[Status(0)]);
        (await fixture.Repo.PreferencesAsync(Scope,GridPreferenceOperation.Get,null,Token)).ShouldSucceed().Revision.Should().Be(0);
        (await fixture.Repo.PreferencesAsync(Scope,GridPreferenceOperation.Get,null,Token)).ShouldSucceed().Preferences.Should().NotBeNull();
        var request=new SaveDataTablePreferencesRequestDto{ExpectedRevision=1,Preferences=new()};
        (await fixture.Repo.PreferencesAsync(Scope,GridPreferenceOperation.Save,request,Token)).ShouldSucceed().Revision.Should().Be(2);
        var conflict = (await fixture.Repo.PreferencesAsync(Scope,GridPreferenceOperation.Save,request,Token)).ShouldFail();
        conflict.Code.Should().Be("PREFERENCES_CONFLICT");
        conflict.Message.Should().Be(DataTableErrors.PreferencesConflict(2).Message);
        (await fixture.Repo.PreferencesAsync(Scope,GridPreferenceOperation.Delete,null,Token)).ShouldSucceed();
    }

    [Theory]
    [InlineData(1,"ORGANIZATION_NOT_FOUND")]
    [InlineData(2,"ORGANIZATION_FORBIDDEN")]
    [InlineData(3,"INVALID_PREFERENCES")]
    public async Task PreferencePermissionAndValidationFailuresAreResults(int status,string code)
    {
        using var fixture=new Fixture([Status(status)]);
        (await fixture.Repo.PreferencesAsync(Scope,GridPreferenceOperation.Get,null,Token)).ShouldFail().Code.Should().Be(code);
    }

    [Fact]
    public async Task ViewReadAndMutationsReturnScopedRowsAndTypedFailures()
    {
        using var fixture=new Fixture([Status(0),View()], [Status(0),View()], [ViewOutcome(0,1)],[Status(0),View()],
            [ViewOutcome(0,1)],[Status(0),View()],[ViewOutcome(0,1)],[Status(0),View()],[ViewOutcome(0,1)],
            [Status(5)],[Status(6)],[Status(2)],[Status(3)]);
        (await fixture.Repo.ViewsAsync(Scope,GridViewOperation.List,null,null,Token)).ShouldSucceed().Single().Id.Should().Be(1);
        (await fixture.Repo.ViewsAsync(Scope,GridViewOperation.Get,1,null,Token)).ShouldSucceed().Single().IsOwner.Should().BeTrue();
        var request=new SaveDataTableViewRequestDto{Name="Private",Configuration=new()};
        foreach(var operation in new[]{GridViewOperation.Create,GridViewOperation.Update,GridViewOperation.Default})
            (await fixture.Repo.ViewsAsync(Scope,operation,1,request,Token)).ShouldSucceed().Single().Id.Should().Be(1);
        (await fixture.Repo.ViewsAsync(Scope,GridViewOperation.Delete,1,null,Token)).ShouldSucceed().Should().BeEmpty();
        (await fixture.Repo.ViewsAsync(Scope,GridViewOperation.Get,1,null,Token)).ShouldFail().Code.Should().Be("VIEW_NOT_FOUND");
        (await fixture.Repo.ViewsAsync(Scope,GridViewOperation.Create,null,request,Token)).ShouldFail().Code.Should().Be("VIEW_NAME_CONFLICT");
        (await fixture.Repo.ViewsAsync(Scope,GridViewOperation.Create,null,request,Token)).ShouldFail().Code.Should().Be("ORGANIZATION_FORBIDDEN");
        (await fixture.Repo.ViewsAsync(Scope,GridViewOperation.Create,null,request,Token)).ShouldFail().Code.Should().Be("INVALID_VIEW_CONFIGURATION");
    }

    [Fact]
    public async Task ScopeCannotReturnSharedOwnOrUnknownProjection()
    {
        using var fixture=new Fixture([Status(0),View(shared:true)], [Status(0),View(table:"WeatherForecasts")],
            [Status(0),View(json:"null")],[Status(0),View(owner:false)]);
        for(var i=0;i<4;i++)(await fixture.Repo.ViewsAsync(Scope,GridViewOperation.List,null,null,Token)).ShouldFail();
    }

    [Theory]
    [InlineData("CREATED",null)]
    [InlineData("ORG_NOT_FOUND","ORGANIZATION_NOT_FOUND")]
    [InlineData("FORBIDDEN","ORGANIZATION_FORBIDDEN")]
    [InlineData("QUOTA","EXPORT_QUOTA_EXCEEDED")]
    [InlineData("UNKNOWN","EXPORT_ERROR")]
    public async Task ExportCreationMapsSqlPermissionAndQuota(string outcome,string? code)
    {
        using var fixture=new Fixture([Table([("Outcome",typeof(string))],[outcome])]);
        var result=await fixture.Repo.CreateExportAsync(Scope,new("[]",null,"[]",1,20,true,null,null),Token);
        if(code is null)result.ShouldSucceed().RequestId.Should().NotBeEmpty();
        else result.ShouldFail().Code.Should().Be(code);
    }

    [Fact]
    public async Task ExportLookupRejectsWrongScopeAndPrivateWorkerIsExplicit()
    {
        using var fixture=new Fixture([Status(0),Export()], [Status(3)], [Status(2)], [Status(0),Export(org:102)],
            [Export()], [EmptyExport()]);
        (await fixture.Repo.GetExportAsync(101,12,Id,Token)).ShouldSucceed().OrganizationId.Should().Be(101);
        (await fixture.Repo.GetExportAsync(101,12,Id,Token)).ShouldFail().Code.Should().Be("EXPORT_NOT_FOUND");
        (await fixture.Repo.GetExportAsync(101,12,Id,Token)).ShouldFail().Code.Should().Be("ORGANIZATION_FORBIDDEN");
        (await fixture.Repo.GetExportAsync(101,12,Id,Token)).ShouldFail();
        (await fixture.Repo.ResolveWorkerExportAsync(12,Id,Token)).ShouldSucceed();
        (await fixture.Repo.ResolveWorkerExportAsync(12,Id,Token)).ShouldFail().Code.Should().Be("EXPORT_NOT_FOUND");
        fixture.Commands[4].CommandText.Should().Be("sp_GetScopedExportWorkerRequest");
    }

    [Theory]
    [InlineData(1,"ORGANIZATION_NOT_FOUND")]
    [InlineData(2,"ORGANIZATION_FORBIDDEN")]
    [InlineData(3,"INVALID_TABLE_REQUEST")]
    [InlineData(4,"GRID_GROUP_LIMIT_EXCEEDED")]
    [InlineData(99,"GRID_PRIVATE_PROJECTION_INVALID")]
    public async Task ProviderExpectedFailuresAreTyped(int status,string code)
    {
        using var fixture=new Fixture([DefinitionStatus(0,1),Definition(),Columns("Id","Subject")],[Status(status)]);
        var scoped=(await fixture.Repo.GetDefinitionAsync(101,12,null,Token)).ShouldSucceed();
        (await fixture.Provider.ExecuteAsync(Scope,new(),scoped.Definition,Token)).ShouldFail().Code.Should().Be(code);
    }

    [Fact]
    public async Task ProviderFailsClosedOnUnexpectedRawRowsOrOversizeCounts()
    {
        using var fixture=new Fixture([DefinitionStatus(0,1),Definition(),Columns("Id","Subject")],
            [Status(0),Table([("Notes",typeof(string))],["secret"]),Table([("TotalCount",typeof(long))],[1L])],
            [Status(0),Table([("Id",typeof(long))],[1L]),Table([("TotalCount",typeof(long))],[(long)int.MaxValue+1])],
            [Status(0),Table([("Subject",typeof(string))],["no id"]),Table([("TotalCount",typeof(long))],[1L])]);
        var scoped=(await fixture.Repo.GetDefinitionAsync(101,12,null,Token)).ShouldSucceed();
        for(var i=0;i<3;i++)(await fixture.Provider.ExecuteAsync(Scope,new(),scoped.Definition,Token)).ShouldFail();
    }

    [Fact]
    public async Task ScopedInfrastructureFailuresAreClassifiedWithoutLoggingInputOrExceptionText()
    {
        var logger=new RecordingLogger<LabRequestGridRepository>();
        var repo=new LabRequestGridRepository(new ThrowingConnectionFactory(),logger);
        (await repo.GetDefinitionAsync(101,12,null,Token)).ShouldFail().Message.Should().NotContain("Salary");
        logger.Entries.Should().Contain(entry=>entry.Exception==null);
        using var fixture=new Fixture([DefinitionStatus(0,1),Definition(),Columns("Id","Subject")]);
        var scoped=(await fixture.Repo.GetDefinitionAsync(101,12,null,Token)).ShouldSucceed();
        var providerLogger=new RecordingLogger<LabRequestGridDataProvider>();
        var provider=new LabRequestGridDataProvider(new ThrowingConnectionFactory(),providerLogger);
        (await provider.ExecuteAsync(Scope,new(),scoped.Definition,Token)).ShouldFail().Message.Should().NotContain("Salary");
        providerLogger.Entries.Should().Contain(entry=>entry.Exception==null);
    }

    [Fact]
    public async Task WeatherProvider_PreservesParameterContractAndFiltersProjection()
    {
        var rowVersion = new byte[] { 0, 1, 2, 3, 4, 5, 6, 255 };
        var rows = Table([("Id", typeof(int)), ("Summary", typeof(string)), ("__version", typeof(byte[])), ("Private", typeof(string))],
            [7, "Rain", rowVersion, "hidden"], [8, "Sun", new byte[] { 1, 2 }, "hidden"]);
        using var fixture = new Fixture([rows, Table([("TotalCount", typeof(int))], [12])]);
        var request = new DataTableQueryRequestDto
        {
            Search = " ", Page = 2, PageSize = 10,
            Filters = [new() { Id = "Summary", Operator = "equals", Value = JsonSerializer.SerializeToElement("Rain") }],
            Sorting = [new() { Id = "Id", Desc = true }]
        };
        var page = (await fixture.WeatherProvider.ExecuteAsync(request, WeatherDefinition(), Token)).ShouldSucceed();
        page.Page.Should().Be(2);
        page.TotalCount.Should().Be(12);
        page.Items[0].Keys.Should().BeEquivalentTo(new[] { "Id", "Summary", "__version" });
        page.Items[0]["__version"].Should().Be("00010203040506FF");
        page.Items[1].Keys.Should().BeEquivalentTo(new[] { "Id", "Summary" });
        fixture.WeatherProvider.TableKey.Should().Be("WeatherForecasts");
        var command = fixture.Commands.Single();
        command.CommandText.Should().Be("sp_WeatherForecast_GridData");
        command.Parameters["Search"].Value.Should().Be(DBNull.Value);
        command.Parameters["GroupBy"].Value.Should().Be(DBNull.Value);
        command.Parameters["GroupByJson"].Value.Should().Be(DBNull.Value);
        command.Parameters["GroupPathJson"].Value.Should().Be(DBNull.Value);
        command.Parameters["Page"].Value.Should().Be(2);
        command.Parameters["PageSize"].Value.Should().Be(10);
        using var filters = JsonDocument.Parse((string)command.Parameters["FiltersJson"].Value!);
        filters.RootElement[0].GetProperty("value").GetString().Should().Be("Rain");
        using var sorting = JsonDocument.Parse((string)command.Parameters["SortingJson"].Value!);
        sorting.RootElement[0].GetProperty("desc").GetBoolean().Should().BeTrue();
        fixture.OpenTokens.Should().Equal(Token);
    }

    [Fact]
    public async Task WeatherProvider_SerializesNestedFilterProgramAndGroupParameters()
    {
        DataTableFilterDto Rule(string value) => new() { Id = "Summary", Operator = "equals", Value = JsonSerializer.SerializeToElement(value) };
        var request = new DataTableQueryRequestDto
        {
            Search = "rain", GroupBy = [" Summary ", "Id"],
            Filters = [Rule("flat")],
            FilterGroup = new()
            {
                Operator = "and", Filters = [Rule("a"), Rule("b")],
                Groups = [new() { Operator = "or", Filters = [Rule("c"), Rule("d")] }]
            }
        };
        var groupRows = Table([("Summary", typeof(string)), ("__count", typeof(int)), ("__level", typeof(int))], ["Rain", 1, 0]);
        using var fixture = new Fixture([groupRows, Table([("TotalCount", typeof(int))], [1])],
            [Table([("Summary", typeof(string))], ["Rain"]), Table([("TotalCount", typeof(int))], [1])],
            [Table([("Id", typeof(int)), ("Summary", typeof(string))], [7, "Rain"]), Table([("TotalCount", typeof(int))], [1])]);
        var page = (await fixture.WeatherProvider.ExecuteAsync(request, WeatherDefinition(), Token)).ShouldSucceed();
        page.Items.Single()["__count"].Should().Be(1);
        page.Items.Single()["__level"].Should().Be(0);
        var command = fixture.Commands[0];
        command.Parameters["Search"].Value.Should().Be("rain");
        command.Parameters["GroupBy"].Value.Should().Be(DBNull.Value);
        using var grouping = JsonDocument.Parse((string)command.Parameters["GroupByJson"].Value!);
        grouping.RootElement.EnumerateArray().Select(x => x.GetString()).Should().Equal("Summary", "Id");
        using var filters = JsonDocument.Parse((string)command.Parameters["FiltersJson"].Value!);
        filters.RootElement.GetProperty("filters").EnumerateArray().Select(x => x.GetProperty("value").GetString())
            .Should().Equal("a", "b", "c", "d", "flat");
        filters.RootElement.GetProperty("program").EnumerateArray().Select(x => x.GetInt32())
            .Should().Equal(0, 1, -1, 2, 3, -2, -1, 4, -1);

        (await fixture.WeatherProvider.ExecuteAsync(new() { GroupBy = [" Summary "] }, WeatherDefinition(), Token)).ShouldSucceed();
        fixture.Commands[1].Parameters["GroupBy"].Value.Should().Be("Summary");
        var detail = new DataTableQueryRequestDto { GroupPath = [new() { Id = "Summary", Value = JsonSerializer.SerializeToElement("Rain") }] };
        (await fixture.WeatherProvider.ExecuteAsync(detail, WeatherDefinition(), Token)).ShouldSucceed().Items.Single()["Id"].Should().Be(7);
        using var path = JsonDocument.Parse((string)fixture.Commands[2].Parameters["GroupPathJson"].Value!);
        path.RootElement[0].GetProperty("value").GetString().Should().Be("Rain");
    }

    [Fact]
    public async Task ScopedProvider_GroupAndDetailRequestsPreserveDemandAndCountBoundaries()
    {
        using var fixture = new Fixture([DefinitionStatus(0, 1), Definition(), Columns("Id", "Subject")],
            [Status(0), Table([("Subject", typeof(string)), ("__count", typeof(long)), ("__level", typeof(int))], ["A", 2L, 0]), Table([("TotalCount", typeof(long))], [1L])],
            [Status(0), Table([("Id", typeof(long)), ("Subject", typeof(string))], [7L, "A"]), Table([("TotalCount", typeof(long))], [(long)int.MaxValue])],
            [Status(0), Table([("Id", typeof(long))]), Table([("TotalCount", typeof(long))], [0L])],
            [Status(0), Table([("Id", typeof(long))]), Table([("TotalCount", typeof(long))], [-1L])]);
        var definition = (await fixture.Repo.GetDefinitionAsync(101, 12, null, Token)).ShouldSucceed().Definition;
        var grouped = (await fixture.Provider.ExecuteAsync(Scope, new() { GroupBy = [" Subject "], Search = "A" }, definition, Token)).ShouldSucceed();
        grouped.Items.Single()["__count"].Should().Be(2L);
        grouped.Items.Single().Should().NotContainKey("Id");
        fixture.Commands[1].Parameters["Search"].Value.Should().Be("A");
        fixture.Commands[1].Parameters["GroupByJson"].Value.Should().Be("[\"Subject\"]");
        fixture.Commands[1].Parameters["GroupPathJson"].Value.Should().Be(DBNull.Value);

        var detail = new DataTableQueryRequestDto { GroupPath = [new() { Id = "Subject", Value = JsonSerializer.SerializeToElement("A") }], Search = " " };
        var detailed = (await fixture.Provider.ExecuteAsync(Scope, detail, definition, Token)).ShouldSucceed();
        detailed.Items.Single()["Id"].Should().Be("7");
        detailed.TotalCount.Should().Be(int.MaxValue);
        fixture.Commands[2].Parameters["Search"].Value.Should().Be(DBNull.Value);
        fixture.Commands[2].Parameters["GroupByJson"].Value.Should().Be(DBNull.Value);
        using var path = JsonDocument.Parse((string)fixture.Commands[2].Parameters["GroupPathJson"].Value!);
        path.RootElement[0].GetProperty("value").GetString().Should().Be("A");
        (await fixture.Provider.ExecuteAsync(Scope, new(), definition, Token)).ShouldSucceed().Items.Should().BeEmpty();
        (await fixture.Provider.ExecuteAsync(Scope, new(), definition, Token)).ShouldFail().Code.Should().Be("GRID_GROUP_LIMIT_EXCEEDED");
        fixture.OpenTokens.Should().HaveCount(5).And.OnlyContain(x => x == Token);
    }

    [Fact]
    public async Task ScopedProjection_ConvertsDatesNullsAndMetadataAndRejectsMalformedRows()
    {
        using var fixture = new Fixture([DefinitionStatus(0, 1), Definition(), Columns("Id", "Subject", "CreatedAt", "UpdatedAt")]);
        var def = (await fixture.Repo.GetDefinitionAsync(101, 12, null, Token)).ShouldSucceed().Definition;
        var date = new DateTime(2040, 2, 29, 0, 0, 0, DateTimeKind.Unspecified);
        var raw = new Dictionary<string, object> { ["Id"] = 7, ["Subject"] = DBNull.Value, ["CreatedAt"] = date, ["UpdatedAt"] = date, ["__count"] = (long)int.MaxValue, ["__level"] = 1 };
        var row = LabRequestGridDataProvider.NormalizeRow(raw, def, Scope.Required).ShouldSucceed();
        row["Id"].Should().Be("7");
        row["Subject"].Should().BeNull();
        ((DateTime)row["CreatedAt"]).Kind.Should().Be(DateTimeKind.Utc);
        ((DateTime)row["UpdatedAt"]).Kind.Should().Be(DateTimeKind.Utc);
        row["__count"].Should().Be((long)int.MaxValue);
        row["__level"].Should().Be(1);
        LabRequestGridDataProvider.NormalizeRow(new Dictionary<string, object> { ["__count"] = (long)int.MaxValue + 1 }, def, Scope.Required)
            .ShouldFail().Code.Should().Be("GRID_GROUP_LIMIT_EXCEEDED");
        LabRequestGridDataProvider.NormalizeRow(new Dictionary<string, object> { ["Subject"] = "A", ["subject"] = "B" }, def, Scope.Required).ShouldFail();
        LabRequestGridDataProvider.NormalizeRow(new Dictionary<string, object> { ["Id"] = "01" }, def, Scope.Required).ShouldFail();
        LabRequestGridDataProvider.NormalizeRow(new Dictionary<string, object> { ["Notes"] = "hidden" }, def, Scope.Required).ShouldFail();
        LabRequestGridDataProvider.NormalizeRow(new Dictionary<string, object> { ["LineCount"] = 1 }, def, Scope.Required).ShouldFail();
        LabRequestGridDataProvider.NormalizeRow(raw, def, LabRequestGridAccessMask.None).ShouldFail();
        LabRequestGridDataProvider.NormalizeRow(raw, def with { TableKey = "WeatherForecasts" }, Scope.Required).ShouldFail();
    }

    [Fact]
    public async Task RepositoryDefinition_RejectsWrongTableEmptyAndDuplicateColumns()
    {
        var wrong = Definition();
        wrong.Rows[0]["TableKey"] = "WeatherForecasts";
        using var fixture = new Fixture([DefinitionStatus(0, 1), wrong, Columns("Id")],
            [DefinitionStatus(0, 1), Definition(), Columns()],
            [DefinitionStatus(0, 1), Definition(), Columns("Subject", "subject")]);
        for (var i = 0; i < 3; i++)
            (await fixture.Repo.GetDefinitionAsync(101, 12, Scope.Required, Token)).ShouldFail().Code.Should().Be("GRID_PRIVATE_PROJECTION_INVALID");
        foreach (var command in fixture.Commands)
        {
            command.CommandText.Should().Be("sp_LabRequestGrid_Definition");
            command.Parameters["organizationId"].Value.Should().Be(101L);
            command.Parameters["actorUserId"].Value.Should().Be(12);
            command.Parameters["RequiredAccessMask"].Value.Should().Be((byte)1);
        }
    }

    [Fact]
    public async Task RepositoryCommands_PreservePreferencesViewAndExportPayload()
    {
        var all = new LabRequestGridAccess(101, 12, LabRequestGridAccessMask.AllRows);
        using var fixture = new Fixture([PreferenceOutcome(0, 2)], [ViewOutcome(0, 1)], [Status(0), View(shared: true)],
            [Table([("Outcome", typeof(string))], ["CREATED"])], [Status(0), Export()]);
        var preferences = new SaveDataTablePreferencesRequestDto { ExpectedRevision = 1, Preferences = new() { Density = "compact", PageSize = 50 } };
        (await fixture.Repo.PreferencesAsync(Scope, GridPreferenceOperation.Save, preferences, Token)).ShouldSucceed().Revision.Should().Be(2);
        var pref = fixture.Commands[0];
        pref.CommandText.Should().Be("sp_LabRequestGrid_Preferences");
        pref.Parameters["Operation"].Value.Should().Be("save");
        pref.Parameters["ExpectedRevision"].Value.Should().Be(1);
        pref.Parameters["SchemaVersion"].Value.Should().Be(1);
        using var prefJson = JsonDocument.Parse((string)pref.Parameters["PreferencesJson"].Value!);
        prefJson.RootElement.GetProperty("pageSize").GetInt32().Should().Be(50);
        var view = new SaveDataTableViewRequestDto { Name = "Shared", IsShared = true, Configuration = new() { Search = "A" } };
        (await fixture.Repo.ViewsAsync(all, GridViewOperation.Create, null, view, Token)).ShouldSucceed().Single().IsShared.Should().BeTrue();
        var viewCommand = fixture.Commands[1];
        viewCommand.CommandText.Should().Be("sp_LabRequestGrid_Views");
        viewCommand.Parameters["Operation"].Value.Should().Be("create");
        viewCommand.Parameters["IsShared"].Value.Should().Be(true);
        using var viewJson = JsonDocument.Parse((string)viewCommand.Parameters["ConfigurationJson"].Value!);
        viewJson.RootElement.GetProperty("search").GetString().Should().Be("A");
        fixture.Commands[2].Parameters["Operation"].Value.Should().Be("get");
        fixture.Commands[2].Parameters["IsShared"].Value.Should().Be(false);

        var payload = new ExportRequestPayload("[]", "A", "[]", 1, 20, true, null, null);
        var export = (await fixture.Repo.CreateExportAsync(Scope, payload, Token)).ShouldSucceed();
        export.Message.Should().NotBeNullOrWhiteSpace();
        var exportCommand = fixture.Commands[3];
        exportCommand.CommandText.Should().Be("sp_CreateExportRequest");
        exportCommand.Parameters["RequestId"].Value.Should().Be(export.RequestId);
        exportCommand.Parameters["UserId"].Value.Should().Be(12);
        exportCommand.Parameters["OrganizationId"].Value.Should().Be(101L);
        exportCommand.Parameters["Search"].Value.Should().Be("A");
        exportCommand.Parameters["AllFiltered"].Value.Should().Be(true);
        (await fixture.Repo.GetExportAsync(101, 12, Id, Token)).ShouldSucceed();
        fixture.Commands[4].CommandText.Should().Be("sp_GetScopedExportRequest");
        fixture.OpenTokens.Should().HaveCount(5).And.OnlyContain(x => x == Token);
    }

    [Fact]
    public async Task WorkerExport_RejectsZeroOrganizationAndMismatchedActorOrIdentity()
    {
        var wrongActor = Export();
        wrongActor.Rows[0]["UserId"] = 99;
        var wrongId = Export();
        wrongId.Rows[0]["RequestId"] = Guid.Empty;
        using var fixture = new Fixture([Export(0)], [wrongActor], [wrongId]);
        for (var i = 0; i < 3; i++)
            (await fixture.Repo.ResolveWorkerExportAsync(12, Id, Token)).ShouldFail().Code.Should().Be("GRID_PRIVATE_PROJECTION_INVALID");
    }

    [Fact]
    public async Task WeatherProvider_ChildOnlyFilterAndExplicitEmptyGroupingPreserveFlatQuery()
    {
        DataTableFilterGroupDto Child(string value) => new()
        {
            Operator = "and",
            Filters = [new() { Id = "Summary", Operator = "equals", Value = JsonSerializer.SerializeToElement(value) }]
        };
        var detail = new DataTableQueryRequestDto
        {
            GroupBy = [],
            FilterGroup = new() { Operator = "or", Groups = [Child("Rain"), Child("Sun")] }
        };
        using var fixture = new Fixture([Table([("Id", typeof(int)), ("Summary", typeof(string))], [7, "Rain"]),
            Table([("TotalCount", typeof(int))], [1])]);
        (await fixture.WeatherProvider.ExecuteAsync(detail, WeatherDefinition(), Token)).ShouldSucceed().Items.Single()["Id"].Should().Be(7);
        var command = fixture.Commands.Single();
        command.Parameters["GroupBy"].Value.Should().Be(DBNull.Value);
        command.Parameters["GroupByJson"].Value.Should().Be(DBNull.Value);
        using var filters = JsonDocument.Parse((string)command.Parameters["FiltersJson"].Value!);
        filters.RootElement.GetProperty("filters").EnumerateArray().Select(x => x.GetProperty("value").GetString()).Should().Equal("Rain", "Sun");
        filters.RootElement.GetProperty("program").EnumerateArray().Select(x => x.GetInt32()).Should().Equal(0, 1, -2);
    }

    [Fact]
    public async Task ScopedProvider_ExplicitEmptyGroupingStillRequiresNonNullIdentity()
    {
        using var fixture = new Fixture([DefinitionStatus(0, 1), Definition(), Columns("Id", "Subject")],
            [Status(0), Table([("Id", typeof(long)), ("Subject", typeof(string))], [DBNull.Value, "A"]), Table([("TotalCount", typeof(long))], [1L])],
            [Status(0), Table([("Id", typeof(long)), ("Subject", typeof(string))], [7L, "A"]), Table([("TotalCount", typeof(long))], [1L])]);
        var definition = (await fixture.Repo.GetDefinitionAsync(101, 12, null, Token)).ShouldSucceed().Definition;
        var request = new DataTableQueryRequestDto { GroupBy = [] };
        (await fixture.Provider.ExecuteAsync(Scope, request, definition, Token)).ShouldFail().Code.Should().Be("GRID_PRIVATE_PROJECTION_INVALID");
        (await fixture.Provider.ExecuteAsync(Scope, request, definition, Token)).ShouldSucceed().Items.Single()["Id"].Should().Be("7");
        fixture.Commands[1].Parameters["GroupByJson"].Value.Should().Be(DBNull.Value);
    }

    [Fact]
    public async Task ExportTraceContext_IsAvailableOnlyToValidatedWorker()
    {
        const string trace = "00-0123456789abcdef0123456789abcdef-0123456789abcdef-01";
        var callerRow = Export();
        callerRow.Columns.Add("TraceParent", typeof(string));
        callerRow.Rows[0]["TraceParent"] = trace;
        var workerRow = Export();
        workerRow.Columns.Add("TraceParent", typeof(string));
        workerRow.Rows[0]["TraceParent"] = trace;
        using var fixture = new Fixture([Status(0), callerRow], [workerRow]);
        (await fixture.Repo.GetExportAsync(101, 12, Id, Token)).ShouldSucceed().TraceParent.Should().BeNull();
        (await fixture.Repo.ResolveWorkerExportAsync(12, Id, Token)).ShouldSucceed().TraceParent.Should().Be(trace);
    }

    private static DataTableDefinitionDto WeatherDefinition()
    {
        DataTableColumnDefinitionDto Column(string key, string type) =>
            new(key, key, null, type, "text", null, true, 1, null, null, null, null,
                true, true, true, true, true, true, false, null, ["equals"], null, null);
        return new("WeatherForecasts", "Weather", null, 1, 20, 100, "comfortable",
            new(true, true, true, true, true, true, true), [Column("Id", "integer"), Column("Summary", "string")]);
    }

    private static DataTable Status(int status)=>Table([("Status",typeof(int))],[status]);
    private static DataTable DefinitionStatus(int status,byte mask)=>Table([("Status",typeof(int)),("AccessMask",typeof(byte))],[status,mask]);
    internal static DataTable Definition()=>Table([("TableKey",typeof(string)),("Title",typeof(string)),("Description",typeof(string)),("DefinitionVersion",typeof(int)),
        ("DefaultPageSize",typeof(int)),("MaxPageSize",typeof(int)),("DefaultDensity",typeof(string)),("AllowGlobalSearch",typeof(bool)),
        ("AllowColumnReorder",typeof(bool)),("AllowColumnResize",typeof(bool)),("AllowColumnVisibility",typeof(bool)),("AllowColumnPinning",typeof(bool)),
        ("AllowSelection",typeof(bool)),("AllowExport",typeof(bool))],
        ["LabRequests","Requests",DBNull.Value,1,20,100,"comfortable",true,true,true,true,true,true,true]);
    internal static DataTable Columns(params string[] keys)
    {
        var table=Table([("ColumnKey",typeof(string)),("Title",typeof(string)),("Description",typeof(string)),("DataType",typeof(string)),("Renderer",typeof(string)),
            ("Format",typeof(string)),("IsSortable",typeof(bool)),("IsFilterable",typeof(bool)),("IsVisibleByDefault",typeof(bool)),("IsAlwaysVisible",typeof(bool)),
            ("IsSearchable",typeof(bool)),("IsResizable",typeof(bool)),("IsReorderable",typeof(bool)),("IsPinnable",typeof(bool)),("SortOrder",typeof(int)),
            ("Width",typeof(int)),("MinWidth",typeof(int)),("MaxWidth",typeof(int)),("Alignment",typeof(string)),("FilterType",typeof(string)),
            ("AllowedOperatorsJson",typeof(string)),("DefaultValue",typeof(string)),("MetadataJson",typeof(string))]);
        foreach(var key in keys)table.Rows.Add(key,key,DBNull.Value,"string","text",DBNull.Value,true,true,true,false,true,true,true,true,1,
            DBNull.Value,DBNull.Value,DBNull.Value,DBNull.Value,DBNull.Value,"[\"equals\",\"in\"]",DBNull.Value,DBNull.Value);
        return table;
    }
    internal static DataTable EmptyPreference()=>Table([("PreferencesJson",typeof(string)),("SchemaVersion",typeof(int)),("Revision",typeof(int)),("UpdatedAt",typeof(DateTime))]);
    private static DataTable Preference(string json){var t=EmptyPreference();t.Rows.Add(json,1,1,DateTime.UtcNow);return t;}
    private static DataTable PreferenceOutcome(int status,int rev)=>Table([("Status",typeof(int)),("Revision",typeof(int)),("UpdatedAt",typeof(DateTime))],[status,rev,DateTime.UtcNow]);
    private static DataTable ViewOutcome(int status,int id)=>Table([("Status",typeof(int)),("Id",typeof(int))],[status,id]);
    internal static DataTable View(bool shared=false,bool owner=true,string table="LabRequests",string json="""{"schemaVersion":1}""") =>
        Table([("Id",typeof(int)),("TableKey",typeof(string)),("Name",typeof(string)),("Description",typeof(string)),("ConfigurationJson",typeof(string)),
            ("IsDefault",typeof(bool)),("IsShared",typeof(bool)),("IsOwner",typeof(bool)),("CreatedAt",typeof(DateTime)),("UpdatedAt",typeof(DateTime))],
            [1,table,"Private",DBNull.Value,json,false,shared,owner,DateTime.UtcNow,DateTime.UtcNow]);
    internal static DataTable EmptyExport()=>Table([("RequestId",typeof(Guid)),("OrganizationId",typeof(long)),("AccessMask",typeof(byte)),("UserId",typeof(int)),("TableKey",typeof(string)),
        ("Status",typeof(string)),("FiltersJson",typeof(string)),("Search",typeof(string)),("SortingJson",typeof(string)),("Page",typeof(int)),("PageSize",typeof(int)),
        ("AllFiltered",typeof(bool)),("Format",typeof(string)),("SortColumn",typeof(string)),("SortDirection",typeof(string)),("FileName",typeof(string)),
        ("FilePath",typeof(string)),("ErrorMessage",typeof(string)),("CreatedAt",typeof(DateTime)),("CompletedAt",typeof(DateTime)),("ExpiresAt",typeof(DateTime))]);
    internal static DataTable Export(long org=101){var t=EmptyExport();t.Rows.Add(Id,org,(byte)1,12,"LabRequests","Pending","[]",DBNull.Value,"[]",1,20,true,"csv",
        DBNull.Value,DBNull.Value,DBNull.Value,DBNull.Value,DBNull.Value,DateTime.UtcNow,DBNull.Value,DBNull.Value);return t;}
    internal static DataTable Table((string Name,Type Type)[] columns,params object[][] rows)
    {
        var table=new DataTable();foreach(var col in columns)table.Columns.Add(col.Name,col.Type);
        foreach(var row in rows)table.Rows.Add(row);return table;
    }
    internal sealed class Fixture : IDisposable
    {
        private readonly Queue<DataTable[]> _results;
        private readonly List<DataTable> _tables=[];
        public List<SqlCommand> Commands{get;}=[];
        public LabRequestGridRepository Repo{get;}
        public DataTableRepository GlobalRepo { get; }
        public LabRequestGridDataProvider Provider{get;}
        public WeatherForecastGridDataProvider WeatherProvider{get;}
        public List<CancellationToken> OpenTokens { get; } = [];
        public Fixture(params DataTable[][] results)
        {
            _results=new(results);_tables.AddRange(results.SelectMany(x=>x));
            var connection=new Mock<DbConnection>();
            connection.SetupGet(x=>x.State).Returns(ConnectionState.Open);
            connection.Setup(x=>x.OpenAsync(It.IsAny<CancellationToken>())).Callback<CancellationToken>(OpenTokens.Add).Returns(Task.CompletedTask);
            connection.Protected().Setup<DbCommand>("CreateDbCommand").Returns(()=>
            {
                var parameters=new SqlCommand();Commands.Add(parameters);
                var command=new Mock<DbCommand>();command.SetupAllProperties();
                command.SetupSet(x=>x.CommandText=It.IsAny<string>()).Callback((string value)=>parameters.CommandText=value);
                command.SetupSet(x => x.CommandType = It.IsAny<CommandType>()).Callback<CommandType>(value => parameters.CommandType = value);
                command.Setup(x => x.ExecuteNonQueryAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
                command.Protected().Setup<DbParameterCollection>("DbParameterCollection").Returns(parameters.Parameters);
                command.Protected().Setup<DbParameter>("CreateDbParameter").Returns(()=>new SqlParameter());
                command.Protected().Setup<Task<DbDataReader>>("ExecuteDbDataReaderAsync",ItExpr.IsAny<CommandBehavior>(),ItExpr.IsAny<CancellationToken>())
                    .ReturnsAsync(()=>new DataTableReader(_results.Dequeue()));
                return command.Object;
            });
            var factory=new Mock<IDbConnectionFactory>();factory.Setup(x=>x.CreateConnection()).Returns(connection.Object);
            Repo=new(factory.Object,NullLogger<LabRequestGridRepository>.Instance);
            GlobalRepo = new(factory.Object, NullLogger<DataTableRepository>.Instance);
            Provider=new(factory.Object,NullLogger<LabRequestGridDataProvider>.Instance);
            WeatherProvider=new(factory.Object,NullLogger<WeatherForecastGridDataProvider>.Instance);
        }
        public void Dispose(){foreach(var cmd in Commands)cmd.Dispose();foreach(var t in _tables)t.Dispose();}
    }
}
