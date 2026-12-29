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

    private string? _effectiveCorrelation;
    private bool _useInputCorrelation;

    public void ReturnEffectiveCorrelation(string? value) => _effectiveCorrelation=value;
    public void ReturnPersistedInputCorrelation() => _useInputCorrelation=true;

    public DbConnection Connection { get; }
    public IDbConnectionFactory ConnectionFactory { get; }
    public DbTransaction? AssignedTransaction { get; private set; }
    public List<CancellationToken> OpenTokens { get; } = [];

    public LabRequestSqlFixture(int status, string? payload)
        : this([("Status", typeof(int), status), ("Payload", typeof(string), (object?)payload ?? DBNull.Value)])
    {
    }

    public LabRequestSqlFixture((string Name, Type Type, object Value)[] columns)
    {
        foreach (var column in columns)
            _table.Columns.Add(column.Name, column.Type);
        _table.Rows.Add(columns.Select(x => x.Value).ToArray());
        _command.SetupAllProperties();
        _command.Protected().Setup<DbParameterCollection>("DbParameterCollection").Returns(_parameters.Parameters);
        _command.Protected().Setup<DbParameter>("CreateDbParameter").Returns(() => new SqlParameter());
        _command.Protected().SetupSet<DbTransaction>("DbTransaction", ItExpr.IsAny<DbTransaction>())
            .Callback((DbTransaction transaction) => AssignedTransaction = transaction);
        _command.Protected().SetupGet<DbTransaction?>("DbTransaction").Returns(() => AssignedTransaction);
        _command.Protected().Setup<Task<DbDataReader>>("ExecuteDbDataReaderAsync",
            ItExpr.IsAny<CommandBehavior>(), ItExpr.IsAny<CancellationToken>()).ReturnsAsync(() =>
        {
            if (_parameters.Parameters.Contains("EffectiveCorrelationId"))
                _parameters.Parameters["EffectiveCorrelationId"].Value = _useInputCorrelation
                    ? _parameters.Parameters["CorrelationId"].Value : (object?)_effectiveCorrelation ?? DBNull.Value;
            return _table.CreateDataReader();
        });
        var connection = new Mock<DbConnection>();
        connection.SetupGet(x => x.State).Returns(ConnectionState.Open);
        connection.Setup(x => x.OpenAsync(It.IsAny<CancellationToken>())).Callback<CancellationToken>(OpenTokens.Add).Returns(Task.CompletedTask);
        connection.Protected().Setup<DbCommand>("CreateDbCommand").Returns(_command.Object);
        Connection = connection.Object;
        var factory = new Mock<IDbConnectionFactory>(MockBehavior.Strict);
        factory.Setup(x => x.CreateConnection()).Returns(Connection);
        ConnectionFactory = factory.Object;
    }

    public object Value(string name) => _parameters.Parameters[name].Value!;

    public void AssertProcedure(string procedure)
    {
        _command.Object.CommandText.Should().Be(procedure);
        _command.Object.CommandType.Should().Be(CommandType.StoredProcedure);
    }

    public void AssertCommand(string procedure, long organizationId, int actorUserId)
    {
        AssertProcedure(procedure);
        Value("OrganizationId").Should().Be(organizationId);
        Value("ActorUserId").Should().Be(actorUserId);
    }

    public void Dispose()
    {
        _parameters.Dispose();
        _table.Dispose();
    }
}
