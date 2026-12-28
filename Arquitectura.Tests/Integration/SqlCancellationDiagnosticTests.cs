using System.Data;
using System.Text.Json;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Infrastructure.Persistence;
using Dapper;
using Microsoft.Data.SqlClient;
using Xunit;

namespace Arquitectura.Tests.Integration;

// Disposable diagnostic only. This file must never be merged.
public sealed class SqlCancellationDiagnosticTests
{
    private sealed record Number(int NumberValue, byte Severity, byte State);
    private sealed record Observation(string Scenario, string Type, int? PrimaryNumber,
        Number[] Errors, bool CallerCancelled, string Classification, double ElapsedMs);

    [Fact]
    public async Task ActualProviderCancellationAndFailureNumbers()
    {
        Assert.Equal("1", Environment.GetEnvironmentVariable("CANCEL_DIAGNOSTIC_DISPOSABLE"));
        var evidence = Environment.GetEnvironmentVariable("CANCEL_DIAGNOSTIC_EVIDENCE");
        ArgumentException.ThrowIfNullOrWhiteSpace(evidence);
        var password = Environment.GetEnvironmentVariable("SA_PASSWORD");
        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        var connectionString = new SqlConnectionStringBuilder
        {
            DataSource = "127.0.0.1,1433", InitialCatalog = "Arquitectura", UserID = "sa",
            Password = password, Encrypt = true, TrustServerCertificate = true,
            ConnectTimeout = 5, Pooling = false
        }.ConnectionString;
        var testToken = TestContext.Current.CancellationToken;
        var observations = new List<Observation>();
        async Task<SqlConnection> Open()
        {
            var c = new SqlConnection(connectionString);
            await c.OpenAsync(testToken);
            return c;
        }
        async Task<Observation> Observe(string scenario, Func<Task> action, CancellationToken caller)
        {
            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                await action();
                return new(scenario, "NoException", null, [], caller.IsCancellationRequested,
                    "NoException", System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            }
            catch (Exception e)
            {
                var sql = e as SqlException;
                var error = SqlErrorClassification.Classify(e);
                return new(scenario, e.GetType().FullName ?? e.GetType().Name, sql?.Number,
                    sql?.Errors.Cast<SqlError>().Select(x => new Number(x.Number, x.Class, x.State)).ToArray() ?? [],
                    caller.IsCancellationRequested, error.Code,
                    System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            }
        }
        async Task Execute(SqlConnection c, string command, CancellationToken token, SqlTransaction? transaction = null, int timeout = 15)
        {
            await using var q = c.CreateCommand();
            q.Transaction = transaction;
            q.CommandText = command;
            q.CommandTimeout = timeout;
            await q.ExecuteNonQueryAsync(token);
        }
        async Task<int> Scalar(SqlConnection c, string command)
        {
            await using var q = c.CreateCommand();
            q.CommandText = command;
            q.CommandTimeout = 3;
            return Convert.ToInt32(await q.ExecuteScalarAsync(testToken));
        }
        await using var observer = await Open();
        Assert.Equal(17, await Scalar(observer, "SELECT CONVERT(int, SERVERPROPERTY('ProductMajorVersion'))"));
        try
        {
            await using (var pre = await Open())
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(testToken);
                cts.Cancel();
                observations.Add(await Observe("pre-cancel", () => Execute(pre, "SELECT 1", cts.Token), cts.Token));
            }
            await using (var active = await Open())
            {
                var spid = await Scalar(active, "SELECT @@SPID");
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(testToken);
                var operation = Observe("active-dapper-cancel", async () =>
                {
                    _ = await active.QuerySingleAsync<int>(new CommandDefinition(
                        "WAITFOR DELAY '00:00:12'; SELECT 1", cancellationToken: cts.Token, commandTimeout: 15));
                }, cts.Token);
                var deadline = System.Diagnostics.Stopwatch.StartNew();
                while (await Scalar(observer, $"SELECT COUNT(*) FROM sys.dm_exec_requests WHERE session_id={spid} AND wait_type='WAITFOR'") == 0)
                {
                    Assert.True(deadline.Elapsed < TimeSpan.FromSeconds(5), "Active WAITFOR not observed");
                    await Task.Delay(50, testToken);
                }
                cts.Cancel();
                observations.Add(await operation.WaitAsync(TimeSpan.FromSeconds(10), testToken));
            }
            await using (var timeout = await Open())
                observations.Add(await Observe("command-timeout", () => Execute(timeout, "WAITFOR DELAY '00:00:05'", testToken, timeout: 1), testToken));
            await using (var syntax = await Open())
                observations.Add(await Observe("syntax", () => Execute(syntax, "SELECT (", testToken), testToken));

            // Fixed new table only in the disposable Compose database; never a production or user DB.
            Assert.Equal(0, await Scalar(observer, "SELECT COUNT(*) FROM sys.tables WHERE name='__CancellationDiagnostic'"));
            await Execute(observer, "CREATE TABLE dbo.__CancellationDiagnostic(id int NOT NULL PRIMARY KEY, n int NOT NULL); INSERT dbo.__CancellationDiagnostic VALUES(1,0),(2,0);", testToken);
            try
            {
                await using (var block = await Open())
                await using (var held = (SqlTransaction)await block.BeginTransactionAsync(testToken))
                {
                    await Execute(block, "UPDATE dbo.__CancellationDiagnostic WITH(ROWLOCK) SET n=n+1 WHERE id=1", testToken, held);
                    await using var waiting = await Open();
                    await Execute(waiting, "SET LOCK_TIMEOUT 800", testToken);
                    observations.Add(await Observe("lock-timeout", () => Execute(waiting,
                        "UPDATE dbo.__CancellationDiagnostic WITH(ROWLOCK) SET n=n+1 WHERE id=1", testToken), testToken));
                    await held.RollbackAsync(testToken);
                }
                await using var first = await Open();
                await using var second = await Open();
                await Execute(first, "SET DEADLOCK_PRIORITY LOW", testToken);
                await using var a = (SqlTransaction)await first.BeginTransactionAsync(testToken);
                await using var b = (SqlTransaction)await second.BeginTransactionAsync(testToken);
                await Execute(first, "UPDATE dbo.__CancellationDiagnostic WITH(ROWLOCK) SET n=n+1 WHERE id=1", testToken, a);
                await Execute(second, "UPDATE dbo.__CancellationDiagnostic WITH(ROWLOCK) SET n=n+1 WHERE id=2", testToken, b);
                var victim = Observe("deadlock-low", () => Execute(first,
                    "UPDATE dbo.__CancellationDiagnostic WITH(ROWLOCK) SET n=n+1 WHERE id=2", testToken, a), testToken);
                var survivor = Observe("deadlock-normal", () => Execute(second,
                    "UPDATE dbo.__CancellationDiagnostic WITH(ROWLOCK) SET n=n+1 WHERE id=1", testToken, b), testToken);
                observations.AddRange(await Task.WhenAll(victim, survivor).WaitAsync(TimeSpan.FromSeconds(20), testToken));
                await b.RollbackAsync(testToken);
            }
            finally
            {
                await Execute(observer, "DROP TABLE dbo.__CancellationDiagnostic", CancellationToken.None);
            }
            Assert.Equal(7, observations.Count);
            Assert.All(observations.Where(o => o.Scenario is "pre-cancel" or "active-dapper-cancel"),
                o => { Assert.True(o.CallerCancelled); Assert.NotEqual("NoException", o.Type); });
            Assert.Equal(-2, observations.Single(o => o.Scenario == "command-timeout").PrimaryNumber);
            Assert.Equal(1222, observations.Single(o => o.Scenario == "lock-timeout").PrimaryNumber);
            Assert.Equal(102, observations.Single(o => o.Scenario == "syntax").PrimaryNumber);
            Assert.Equal(1205, observations.Single(o => o.Scenario == "deadlock-low").PrimaryNumber);
            Assert.Equal("NoException", observations.Single(o => o.Scenario == "deadlock-normal").Type);
        }
        finally
        {
            await File.WriteAllTextAsync(Path.Combine(evidence, "direct-provider.json"),
                JsonSerializer.Serialize(observations, new JsonSerializerOptions { WriteIndented = true }), CancellationToken.None);
        }
    }
}
