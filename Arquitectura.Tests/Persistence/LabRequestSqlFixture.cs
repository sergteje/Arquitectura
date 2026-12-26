using System.Data;
using System.Data.Common;
using BuildingBlocks.Abstractions.Persistence;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Moq;
using Moq.Protected;

namespace Arquitectura.Tests.Persistence;

// Script a Dapper response using the real parameter collection and data reader contract.
// SQL authorization/locking/atomicity are verified separately against real SQL Server.
internal sealed class LabRequestSqlFixture : IDisposable
{
    private readonly DataTable _table = new();
    private readonly SqlCommand _parameters = new();
    private readonly Mock<DbCommand> _command = new();

    public DbConnection Connection { get; }
    public IDbConnectionFactory ConnectionFactory { get; }
    public DbTransaction? AssignedTransaction { get; private set; }

    public LabRequestSqlFixture(int status, string? payload)
    {
        _table.Columns.Add("Status", typeof(int));
        _table.Columns.Add("Payload", typeof(string));
        _table.Rows.Add(status, (object?)payload ?? DBNull.Value);
        _command.SetupAllProperties();
        _command.Protected().Setup<DbParameterCollection>("DbParameterCollection").Returns(_parameters.Parameters);
        _command.Protected().Setup<DbParameter>("CreateDbParameter").Returns(() => new SqlParameter());
        _command.Protected().SetupSet<DbTransaction>("DbTransaction", ItExpr.IsAny<DbTransaction>())
            .Callback((DbTransaction transaction) => AssignedTransaction = transaction);
        _command.Protected().SetupGet<DbTransaction?>("DbTransaction").Returns(() => AssignedTransaction);
        _command.Protected().Setup<Task<DbDataReader>>("ExecuteDbDataReaderAsync",
            ItExpr.IsAny<CommandBehavior>(), ItExpr.IsAny<CancellationToken>()).ReturnsAsync(() => _table.CreateDataReader());
        var connection = new Mock<DbConnection>();
        connection.SetupGet(x => x.State).Returns(ConnectionState.Open);
        connection.Setup(x => x.OpenAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        connection.Protected().Setup<DbCommand>("CreateDbCommand").Returns(_command.Object);
        Connection = connection.Object;
        var factory = new Mock<IDbConnectionFactory>(MockBehavior.Strict);
        factory.Setup(x => x.CreateConnection()).Returns(Connection);
        ConnectionFactory = factory.Object;
    }

    public object Value(string name) => _parameters.Parameters[name].Value!;

    public void AssertCommand(string procedure, long organizationId, int actorUserId)
    {
        _command.Object.CommandText.Should().Be(procedure);
        _command.Object.CommandType.Should().Be(CommandType.StoredProcedure);
        Value("OrganizationId").Should().Be(organizationId);
        Value("ActorUserId").Should().Be(actorUserId);
    }

    public void Dispose()
    {
        _parameters.Dispose();
        _table.Dispose();
    }
}
