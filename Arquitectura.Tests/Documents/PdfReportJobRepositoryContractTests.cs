using System.Data;
using System.Data.Common;
using BuildingBlocks.Abstractions.Documents;
using BuildingBlocks.Abstractions.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Modules.Documents.Infrastructure.Persistence;
using Moq;
using Moq.Protected;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Documents;

public sealed class PdfReportJobRepositoryContractTests
{
    private const long Org = 9007199254740993, Request = 9007199254741001;
    private static readonly byte[] Version = [1,2,3,4,5,6,7,8];
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(0,null)]
    [InlineData(1,"PDF_JOB_NOT_AVAILABLE")]
    [InlineData(2,"PDF_JOB_QUOTA")]
    [InlineData(3,"PDF_JOB_INVALID")]
    [InlineData(99,"DATABASE_ERROR")]
    public async Task CreateBindsExplicitScopeAndMapsSqlResults(int code,string? error)
    {
        var now=DateTimeOffset.UtcNow;var id=Guid.NewGuid();
        using var fixture=new Fixture([("Code",typeof(int)),("SourceVersion",typeof(byte[])),("CreatedAt",typeof(DateTimeOffset)),("ExpiresAt",typeof(DateTimeOffset))],
            [code,Version,now,now.AddDays(1)]);
        var result=await fixture.Repository.CreateAsync(Org,7,Request,id,"en-US",Token);
        fixture.Check("Create",("OrganizationId",Org),("OwnerUserId",7),("RequestId",Request),("Id",id),("Locale","en-US"));
        if(error is null)
        {
            Assert.True(result.TryGetValue(out var job)); Assert.NotNull(job);
            Assert.Equal(Request.ToString(System.Globalization.CultureInfo.InvariantCulture),job.RequestId);
            Assert.Equal(Convert.ToHexString(Version),job.SourceVersion);Assert.Equal(id,job.Id);
        }
        else {Assert.True(result.TryGetError(out var actual));Assert.Equal(error,actual.Code);}
    }

    [Theory]
    [InlineData(null)]
    [InlineData("00-1234567890abcdef1234567890abcdef-1234567890abcdef-01")]
    public async Task FindAndClaimUseDapperTypedRowsAndOpaqueExecutionParameters(string? traceParent)
    {
        var id=Guid.NewGuid();var document=Guid.NewGuid();var now=DateTimeOffset.UtcNow;
        using(var fixture=new Fixture([("Id",typeof(Guid)),("RequestId",typeof(long)),("SourceVersion",typeof(byte[])),("Locale",typeof(string)),("State",typeof(string)),("DocumentId",typeof(Guid)),("ErrorCode",typeof(string)),("CreatedAt",typeof(DateTimeOffset)),("ExpiresAt",typeof(DateTimeOffset))],
            [id,Request,Version,"es-ES","Completed",document,DBNull.Value,now,now.AddDays(1)]))
        {
            var result=await fixture.Repository.FindAsync(Org,7,id,Token);
            Assert.True(result.TryGetValue(out var row));Assert.NotNull(row);Assert.Equal(document,row.DocumentId);Assert.Equal("Completed",row.State);
            Assert.Equal(Convert.ToHexString(Version),row.SourceVersion);
            fixture.Check("Find",("OrganizationId",Org),("OwnerUserId",7),("Id",id));
        }
        using(var fixture=new Fixture([("Id",typeof(Guid)),("RequestId",typeof(long)),("SourceVersion",typeof(byte[])),("Locale",typeof(string)),("State",typeof(string)),("DocumentId",typeof(Guid)),("ErrorCode",typeof(string)),("CreatedAt",typeof(DateTimeOffset)),("ExpiresAt",typeof(DateTimeOffset))]))
            Assert.True((await fixture.Repository.FindAsync(Org,7,id,Token)).IsFailure);
        var execution=Guid.NewGuid();
        using(var fixture=new Fixture([("OrganizationId",typeof(long)),("OwnerUserId",typeof(int)),("RequestId",typeof(long)),("SourceVersion",typeof(byte[])),("Locale",typeof(string)),("DocumentId",typeof(Guid)),("TraceParent",typeof(string))],
            [Org,7,Request,Version,"es-ES",document,(object?)traceParent ?? DBNull.Value]))
        {
            var result=await fixture.Repository.ClaimAsync(id,execution,document,Token);
            Assert.True(result.TryGetValue(out var claims));Assert.NotNull(claims);
            var claim=Assert.Single(claims);Assert.Equal(Org,claim.OrganizationId);Assert.Equal(document,claim.DocumentId);Assert.Equal(Version,claim.SourceVersion);Assert.Equal(traceParent,claim.TraceParent);
            fixture.Check("Claim",("Id",id),("ExecutionId",execution),("DocumentId",document));
        }
        using(var fixture=new Fixture([("Id",typeof(Guid))],[id]))
        {
            var result=await fixture.Repository.ClaimDispatchAsync(Token);Assert.True(result.TryGetValue(out var ids));Assert.NotNull(ids);Assert.Equal(id,Assert.Single(ids));fixture.Check("Dispatch");
        }
    }

    [Theory]
    [InlineData(0,null)]
    [InlineData(1,"PDF_JOB_NOT_AVAILABLE")]
    [InlineData(2,"PDF_JOB_CONFLICT")]
    public async Task CancelAndCompleteNeverTreatSqlRejectionsAsSuccess(int code,string? error)
    {
        var id=Guid.NewGuid();var execution=Guid.NewGuid();var document=Guid.NewGuid();var hash=new byte[32];
        using(var fixture=new Fixture([("Code",typeof(int))],[code]))
        {
            var result=await fixture.Repository.CancelAsync(Org,7,id,Token);
            if(error is null) Assert.True(result.IsSuccess);else{Assert.True(result.TryGetError(out var actual));Assert.Equal(error,actual.Code);}
            fixture.Check("Cancel",("OrganizationId",Org),("OwnerUserId",7),("Id",id));
        }
        using(var fixture=new Fixture([("Code",typeof(int))],[code]))
        {
            var result=await fixture.Repository.CompleteAsync(id,execution,document,new(123,hash),Token);
            Assert.Equal(code==0,result.IsSuccess);fixture.Check("Complete",("Id",id),("ExecutionId",execution),("DocumentId",document),("SizeBytes",123L),("Sha256",hash));
        }
        using(var fixture=new Fixture([("Done",typeof(bool))],[code==0]))
        {
            var result=await fixture.Repository.ResolveFailureAsync(id,execution,true,"PDF_JOB_FAILED",Token);
            Assert.Equal(code==0,result.IsSuccess);fixture.Check("ResolveFailure",("Id",id),("ExecutionId",execution),("Retry",true),("ErrorCode","PDF_JOB_FAILED"));
        }
    }

    // Real Dapper parameter binding and result mapping; SQL serialization is separately AuthLive.
    private sealed class Fixture : IDisposable
    {
        private readonly DataTable _table=new();
        private readonly SqlCommand _parameters=new();
        private readonly Mock<DbCommand> _command=new();
        private readonly Guid _scope=Guid.NewGuid();
        public PdfReportJobRepository Repository {get;}
        public Fixture((string Name,Type Type)[] columns,params object[][] rows)
        {
            foreach(var column in columns)_table.Columns.Add(column.Name,column.Type);
            foreach(var row in rows)_table.Rows.Add(row);
            _command.SetupAllProperties();
            _command.Protected().Setup<DbParameterCollection>("DbParameterCollection").Returns(_parameters.Parameters);
            _command.Protected().Setup<DbParameter>("CreateDbParameter").Returns(()=>new SqlParameter());
            _command.Protected().Setup<Task<DbDataReader>>("ExecuteDbDataReaderAsync",ItExpr.IsAny<CommandBehavior>(),ItExpr.IsAny<CancellationToken>()).ReturnsAsync(()=>_table.CreateDataReader());
            var connection=new Mock<DbConnection>();
            connection.SetupGet(x=>x.State).Returns(ConnectionState.Open);
            connection.Setup(x=>x.OpenAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            connection.Protected().Setup<DbCommand>("CreateDbCommand").Returns(_command.Object);
            var connections=new Mock<IDbConnectionFactory>(MockBehavior.Strict);
            connections.Setup(x=>x.CreateConnection()).Returns(connection.Object);
            var files=new Mock<IPrivateDocumentFileStore>();files.SetupGet(x=>x.ScopeId).Returns(Result<Guid>.Success(_scope));
            Repository=new(connections.Object,files.Object,NullLogger<PdfReportJobRepository>.Instance);
        }
        public void Check(string procedure,params (string Name,object Value)[] parameters)
        {
            Assert.Equal("dbo.sp_PdfReport_"+procedure,_command.Object.CommandText);
            Assert.Equal(CommandType.StoredProcedure,_command.Object.CommandType);
            Assert.Equal(_scope,_parameters.Parameters["StorageScope"].Value);
            foreach(var parameter in parameters)Assert.Equal(parameter.Value,_parameters.Parameters[parameter.Name].Value);
        }
        public void Dispose(){_parameters.Dispose();_table.Dispose();}
    }
}
