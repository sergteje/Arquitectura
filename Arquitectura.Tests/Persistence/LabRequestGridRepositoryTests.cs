using System.Data;
using System.Data.Common;
using BuildingBlocks.Abstractions.Persistence;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Modules.DataTable.Contracts;
using Modules.DataTable.Infrastructure.Persistence.Scoped;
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
        (await fixture.Repo.PreferencesAsync(Scope,GridPreferenceOperation.Save,request,Token)).ShouldFail().Code.Should().Be("PREFERENCES_CONFLICT");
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

    private static DataTable Status(int status)=>Table([("Status",typeof(int))],[status]);
    private static DataTable DefinitionStatus(int status,byte mask)=>Table([("Status",typeof(int)),("AccessMask",typeof(byte))],[status,mask]);
    private static DataTable Definition()=>Table([("TableKey",typeof(string)),("Title",typeof(string)),("Description",typeof(string)),("DefinitionVersion",typeof(int)),
        ("DefaultPageSize",typeof(int)),("MaxPageSize",typeof(int)),("DefaultDensity",typeof(string)),("AllowGlobalSearch",typeof(bool)),
        ("AllowColumnReorder",typeof(bool)),("AllowColumnResize",typeof(bool)),("AllowColumnVisibility",typeof(bool)),("AllowColumnPinning",typeof(bool)),
        ("AllowSelection",typeof(bool)),("AllowExport",typeof(bool))],
        ["LabRequests","Requests",DBNull.Value,1,20,100,"comfortable",true,true,true,true,true,true,true]);
    private static DataTable Columns(params string[] keys)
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
    private static DataTable EmptyPreference()=>Table([("PreferencesJson",typeof(string)),("SchemaVersion",typeof(int)),("Revision",typeof(int)),("UpdatedAt",typeof(DateTime))]);
    private static DataTable Preference(string json){var t=EmptyPreference();t.Rows.Add(json,1,1,DateTime.UtcNow);return t;}
    private static DataTable PreferenceOutcome(int status,int rev)=>Table([("Status",typeof(int)),("Revision",typeof(int)),("UpdatedAt",typeof(DateTime))],[status,rev,DateTime.UtcNow]);
    private static DataTable ViewOutcome(int status,int id)=>Table([("Status",typeof(int)),("Id",typeof(int))],[status,id]);
    private static DataTable View(bool shared=false,bool owner=true,string table="LabRequests",string json="""{"schemaVersion":1}""") =>
        Table([("Id",typeof(int)),("TableKey",typeof(string)),("Name",typeof(string)),("Description",typeof(string)),("ConfigurationJson",typeof(string)),
            ("IsDefault",typeof(bool)),("IsShared",typeof(bool)),("IsOwner",typeof(bool)),("CreatedAt",typeof(DateTime)),("UpdatedAt",typeof(DateTime))],
            [1,table,"Private",DBNull.Value,json,false,shared,owner,DateTime.UtcNow,DateTime.UtcNow]);
    private static DataTable EmptyExport()=>Table([("RequestId",typeof(Guid)),("OrganizationId",typeof(long)),("AccessMask",typeof(byte)),("UserId",typeof(int)),("TableKey",typeof(string)),
        ("Status",typeof(string)),("FiltersJson",typeof(string)),("Search",typeof(string)),("SortingJson",typeof(string)),("Page",typeof(int)),("PageSize",typeof(int)),
        ("AllFiltered",typeof(bool)),("Format",typeof(string)),("SortColumn",typeof(string)),("SortDirection",typeof(string)),("FileName",typeof(string)),
        ("FilePath",typeof(string)),("ErrorMessage",typeof(string)),("CreatedAt",typeof(DateTime)),("CompletedAt",typeof(DateTime)),("ExpiresAt",typeof(DateTime))]);
    private static DataTable Export(long org=101){var t=EmptyExport();t.Rows.Add(Id,org,(byte)1,12,"LabRequests","Pending","[]",DBNull.Value,"[]",1,20,true,"csv",
        DBNull.Value,DBNull.Value,DBNull.Value,DBNull.Value,DBNull.Value,DateTime.UtcNow,DBNull.Value,DBNull.Value);return t;}
    private static DataTable Table((string Name,Type Type)[] columns,params object[][] rows)
    {
        var table=new DataTable();foreach(var col in columns)table.Columns.Add(col.Name,col.Type);
        foreach(var row in rows)table.Rows.Add(row);return table;
    }
    private sealed class Fixture : IDisposable
    {
        private readonly Queue<DataTable[]> _results;
        private readonly List<DataTable> _tables=[];
        public List<SqlCommand> Commands{get;}=[];
        public LabRequestGridRepository Repo{get;}
        public LabRequestGridDataProvider Provider{get;}
        public Fixture(params DataTable[][] results)
        {
            _results=new(results);_tables.AddRange(results.SelectMany(x=>x));
            var connection=new Mock<DbConnection>();
            connection.SetupGet(x=>x.State).Returns(ConnectionState.Open);
            connection.Setup(x=>x.OpenAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            connection.Protected().Setup<DbCommand>("CreateDbCommand").Returns(()=>
            {
                var parameters=new SqlCommand();Commands.Add(parameters);
                var command=new Mock<DbCommand>();command.SetupAllProperties();
                command.SetupSet(x=>x.CommandText=It.IsAny<string>()).Callback((string value)=>parameters.CommandText=value);
                command.Protected().Setup<DbParameterCollection>("DbParameterCollection").Returns(parameters.Parameters);
                command.Protected().Setup<DbParameter>("CreateDbParameter").Returns(()=>new SqlParameter());
                command.Protected().Setup<Task<DbDataReader>>("ExecuteDbDataReaderAsync",ItExpr.IsAny<CommandBehavior>(),ItExpr.IsAny<CancellationToken>())
                    .ReturnsAsync(()=>new DataTableReader(_results.Dequeue()));
                return command.Object;
            });
            var factory=new Mock<IDbConnectionFactory>();factory.Setup(x=>x.CreateConnection()).Returns(connection.Object);
            Repo=new(factory.Object,NullLogger<LabRequestGridRepository>.Instance);
            Provider=new(factory.Object,NullLogger<LabRequestGridDataProvider>.Instance);
        }
        public void Dispose(){foreach(var cmd in Commands)cmd.Dispose();foreach(var t in _tables)t.Dispose();}
    }
}
