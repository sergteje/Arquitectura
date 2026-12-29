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

// Real Dapper parameter binding and result mapping; SQL serialization is separately AuthLive.
internal sealed class DocumentSqlFixture : IDisposable
{
    private readonly DataTable _table=new();
    private readonly SqlCommand _parameters=new();
    private readonly Mock<DbCommand> _command=new();
    private readonly Guid _scope=Guid.NewGuid();
    private readonly Mock<DbConnection> _connection = new();
    public PdfReportJobRepository Repository {get;}
    public DocumentRepository Documents {get;}
    public DocumentSqlFixture((string Name,Type Type)[] columns,params object[][] rows)
    {
        foreach(var column in columns)_table.Columns.Add(column.Name,column.Type);
        foreach(var row in rows)_table.Rows.Add(row);
        _command.SetupAllProperties();
        _command.Protected().Setup<DbParameterCollection>("DbParameterCollection").Returns(_parameters.Parameters);
        _command.Protected().Setup<DbParameter>("CreateDbParameter").Returns(()=>new SqlParameter());
        _command.Protected().Setup<Task<DbDataReader>>("ExecuteDbDataReaderAsync",ItExpr.IsAny<CommandBehavior>(),ItExpr.IsAny<CancellationToken>()).ReturnsAsync(()=>_table.CreateDataReader());
        _connection.SetupGet(x=>x.State).Returns(ConnectionState.Open);
        _connection.Setup(x=>x.OpenAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        _connection.Protected().Setup<DbCommand>("CreateDbCommand").Returns(_command.Object);
        var connections=new Mock<IDbConnectionFactory>(MockBehavior.Strict);
        connections.Setup(x=>x.CreateConnection()).Returns(_connection.Object);
        var files=new Mock<IPrivateDocumentFileStore>();files.SetupGet(x=>x.ScopeId).Returns(Result<Guid>.Success(_scope));
        Repository=new(connections.Object,files.Object,NullLogger<PdfReportJobRepository>.Instance);
        Documents=new(connections.Object,files.Object,NullLogger<DocumentRepository>.Instance);
    }
    public void Check(string procedure,params (string Name,object Value)[] parameters)
    {
        Assert.Equal("dbo.sp_PdfReport_"+procedure,_command.Object.CommandText);
        Assert.Equal(CommandType.StoredProcedure,_command.Object.CommandType);
        Assert.Equal(_scope,_parameters.Parameters["StorageScope"].Value);
        AssertOpened();
        foreach(var parameter in parameters)Assert.Equal(parameter.Value,_parameters.Parameters[parameter.Name].Value);
    }
    public void CheckDocument(string procedure, bool scoped, params (string Name, object Value)[] parameters)
    {
        Assert.Equal("dbo.sp_Document_" + procedure, _command.Object.CommandText);
        Assert.Equal(CommandType.StoredProcedure, _command.Object.CommandType);
        if (scoped) Assert.Equal(_scope, _parameters.Parameters["StorageScope"].Value);
        else Assert.False(_parameters.Parameters.Contains("StorageScope"));
        foreach (var parameter in parameters) Assert.Equal(parameter.Value, _parameters.Parameters[parameter.Name].Value);
        AssertOpened();
    }

    private void AssertOpened() => _connection.Verify(
        x => x.OpenAsync(TestContext.Current.CancellationToken), Times.Once);

    public void Dispose(){_parameters.Dispose();_table.Dispose();}
}
