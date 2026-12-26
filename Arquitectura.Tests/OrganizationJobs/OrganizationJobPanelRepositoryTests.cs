using System.Data;
using System.Data.Common;
using BuildingBlocks.Abstractions.Jobs;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Modules.Organizations.Infrastructure.DependencyInjection;
using Modules.Organizations.Infrastructure.Persistence;
using Moq;
using Moq.Protected;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.OrganizationJobs;

public sealed class OrganizationJobPanelRepositoryTests
{
    private static CancellationToken Token=>TestContext.Current.CancellationToken;
    private const long Org=9007199254740993;
    [Theory]
    [InlineData(0,null)]
    [InlineData(1,"ORGANIZATION_NOT_FOUND")]
    [InlineData(2,"ORGANIZATION_FORBIDDEN")]
    [InlineData(3,"ORGANIZATION_JOBS_INVALID")]
    [InlineData(99,"DATABASE_ERROR")]
    public async Task ListMapsTypedHeaderAndPagedRowsWithoutRawJobData(int code,string? error)
    {
        using var fixture=new Fixture(code,withRow:code==0);
        var repo=fixture.Repository(true);
        var result=await repo.ListAsync(Org,7,2,1,Token);
        fixture.Check("dbo.sp_OrganizationJobs_List",("OrganizationId",Org),("OwnerUserId",7),("Page",2),("PageSize",1),("StorageScope",fixture.Scope));
        if(error is null)
        {
            Assert.True(result.TryGetValue(out var page));Assert.NotNull(page);
            Assert.Equal(2,page.TotalCount);Assert.Equal(2,page.Page);Assert.Equal(1,page.PageSize);
            var row=Assert.Single(page.Items);Assert.Equal(fixture.Id,row.Id);Assert.Equal("pdf-report",row.Kind);
            Assert.False(row.CanCancel);Assert.True(row.CanDownload);Assert.False(row.CanRetry);Assert.Null(row.ErrorCode);
        }
        else{Assert.True(result.TryGetError(out var actual));Assert.Equal(error,actual.Code);}
    }
    [Fact]
    public async Task MissingReportsScopeIsTypedFailureWhileDisabledReportsUsesNullScope()
    {
        using var fixture=new Fixture(0,withRow:false);
        Assert.True((await fixture.Repository(false).ListAsync(Org,7,1,20,Token)).IsSuccess);
        fixture.Check("dbo.sp_OrganizationJobs_List",("StorageScope",DBNull.Value));
        var missing=fixture.Repository(true,[]);
        Assert.True((await missing.ListAsync(Org,7,1,20,Token)).TryGetError(out var error));Assert.Equal("DOCUMENT_STORAGE_FAILED",error.Code);
        var invalid=new Mock<IPdfReportJobScope>();invalid.SetupGet(x=>x.ScopeId).Returns(Result<Guid>.Failure(DocumentFileErrors.StorageFailed()));
        Assert.True((await fixture.Repository(true,[invalid.Object]).ListAsync(Org,7,1,20,Token)).IsFailure);
        Assert.True((await fixture.Repository(true,[invalid.Object]).CancelPdfAsync(Org,7,fixture.Id,Token)).IsFailure);
        Assert.True((await fixture.Repository(false).CancelPdfAsync(Org,7,fixture.Id,Token)).IsFailure);
    }
    [Theory]
    [InlineData(0,null)]
    [InlineData(1,"ORGANIZATION_JOB_NOT_AVAILABLE")]
    [InlineData(2,"ORGANIZATION_JOB_CONFLICT")]
    [InlineData(99,"DATABASE_ERROR")]
    public async Task CancellationUsesFeatureProcedureWithAtomicPanelGrantFlag(int code,string? error)
    {
        using var fixture=new Fixture(code,withRow:false,cancel:true);
        var result=await fixture.Repository(true).CancelPdfAsync(Org,7,fixture.Id,Token);
        fixture.Check("dbo.sp_PdfReport_Cancel",("OrganizationId",Org),("OwnerUserId",7),("Id",fixture.Id),("RequirePanelPermissions",true),("StorageScope",fixture.Scope));
        if(error is null)Assert.True(result.IsSuccess);else{Assert.True(result.TryGetError(out var actual));Assert.Equal(error,actual.Code);}
    }
    [Fact]
    public async Task InvalidHeaderAndDatabaseFailureRemainResults()
    {
        using(var fixture=new Fixture(0,withRow:true,total:0)) Assert.True((await fixture.Repository(true).ListAsync(Org,7,1,20,Token)).IsFailure);
        var connections=new Mock<IDbConnectionFactory>();connections.Setup(x=>x.CreateConnection()).Throws(new InvalidOperationException("Disposable outage"));
        var files=new Mock<IPdfReportJobScope>();files.SetupGet(x=>x.ScopeId).Returns(Result<Guid>.Success(Guid.NewGuid()));
        var repo=new OrganizationJobPanelRepository(connections.Object,[files.Object],new(true),NullLogger<OrganizationJobPanelRepository>.Instance);
        Assert.True((await repo.ListAsync(Org,7,1,20,Token)).IsFailure);
        Assert.True((await repo.CancelPdfAsync(Org,7,Guid.NewGuid(),Token)).IsFailure);
    }
    private sealed class Fixture:IDisposable
    {
        private readonly DataSet _results=new();private readonly SqlCommand _parameters=new();private readonly Mock<DbCommand> _command=new();
        private readonly IDbConnectionFactory _connections;
        public Guid Id {get;}=Guid.NewGuid();public Guid Scope {get;}=Guid.NewGuid();
        public Fixture(int code,bool withRow,bool cancel=false,long total=2)
        {
            var header=new DataTable();header.Columns.Add("Code",typeof(int));
            if(cancel)header.Rows.Add(code);else{header.Columns.Add("TotalCount",typeof(long));header.Rows.Add(code,total);}
            _results.Tables.Add(header);
            if(!cancel)
            {
                var t=new DataTable();
                foreach(var (name,type) in new (string,Type)[]{("Id",typeof(Guid)),("Kind",typeof(string)),("State",typeof(string)),("Format",typeof(string)),
                    ("CreatedAt",typeof(DateTimeOffset)),("ExpiresAt",typeof(DateTimeOffset)),("CanDownload",typeof(bool)),("CanCancel",typeof(bool)),("CanRetry",typeof(bool)),("ErrorCode",typeof(string))})
                    t.Columns.Add(name,type);
                if(withRow)t.Rows.Add(Id,"pdf-report","completed","pdf",DateTimeOffset.UtcNow,DateTimeOffset.UtcNow.AddDays(1),true,false,false,DBNull.Value);
                _results.Tables.Add(t);
            }
            _command.SetupAllProperties();_command.Protected().Setup<DbParameterCollection>("DbParameterCollection").Returns(_parameters.Parameters);
            _command.Protected().Setup<DbParameter>("CreateDbParameter").Returns(()=>new SqlParameter());
            _command.Protected().Setup<Task<DbDataReader>>("ExecuteDbDataReaderAsync",ItExpr.IsAny<CommandBehavior>(),ItExpr.IsAny<CancellationToken>()).ReturnsAsync(()=>_results.CreateDataReader());
            var connection=new Mock<DbConnection>();connection.SetupGet(x=>x.State).Returns(ConnectionState.Open);
            connection.Setup(x=>x.OpenAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);connection.Protected().Setup<DbCommand>("CreateDbCommand").Returns(_command.Object);
            var factory=new Mock<IDbConnectionFactory>();factory.Setup(x=>x.CreateConnection()).Returns(connection.Object);_connections=factory.Object;
        }
        public OrganizationJobPanelRepository Repository(bool include,IPdfReportJobScope[]? stores=null)
        {
            var file=new Mock<IPdfReportJobScope>();file.SetupGet(x=>x.ScopeId).Returns(Result<Guid>.Success(Scope));
            return new(_connections,stores??[file.Object],new(include),NullLogger<OrganizationJobPanelRepository>.Instance);
        }
        public void Check(string procedure,params (string Name,object Value)[] parameters)
        {
            Assert.Equal(procedure,_command.Object.CommandText);Assert.Equal(CommandType.StoredProcedure,_command.Object.CommandType);
            foreach(var p in parameters)Assert.Equal(p.Value,_parameters.Parameters[p.Name].Value);
        }
        public void Dispose(){_results.Dispose();_parameters.Dispose();}
    }
}
