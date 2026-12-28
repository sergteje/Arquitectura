using System.Data;
using Microsoft.Data.SqlClient;
using Xunit;

namespace Arquitectura.Tests.Integration;

/// <summary>Fault/restart tests against the isolated SQL service with the deployed procedures.</summary>
public sealed class LiveExportDispatchTests
{
    public static bool LiveServicesEnabled => Environment.GetEnvironmentVariable("RUN_LIVE_INTEGRATION") == "1";

    [Theory(Skip = "Requires the isolated live integration service.", SkipUnless = nameof(LiveServicesEnabled))]
    [InlineData(null,null,null)]
    [InlineData("xlsx","00-1234567890abcdef1234567890abcdef-1234567890abcdef-01","00-1234567890abcdef1234567890abcdef-1234567890abcdef-01")]
    [InlineData("csv","00-1234567890abcdef1234567890abcdef-1234567890abcdef-01-extra",null)]
    [InlineData("xlsx","00-00000000000000000000000000000000-1234567890abcdef-01",null)]
    [Trait("Category", "LiveIntegration")]
    public async Task DurableIntentRecoversAfterEnqueueAndWorkerFailureAndFencesDuplicateCompletion(string? format,string? traceParent,string? expectedTraceParent)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        var token = TestContext.Current.CancellationToken;
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(token);
        var requestId = Guid.NewGuid();
        var userId = Random.Shared.Next(1_000_000, int.MaxValue);
        var fileName = $"test.{format ?? "csv"}";
        var firstLease = Guid.NewGuid();
        var recoveredLease = Guid.NewGuid();

        SqlCommand Procedure(string name, params (string Name, object Value)[] parameters)
        {
            var command = connection.CreateCommand();
            command.CommandType = CommandType.StoredProcedure;
            command.CommandText = name;
            foreach (var (key, value) in parameters)
                command.Parameters.AddWithValue(key, value);
            return command;
        }

        async Task<object?> Scalar(string name, params (string, object)[] parameters)
        {
            await using var command = Procedure(name, parameters);
            return await command.ExecuteScalarAsync(token);
        }

        async Task<bool> Reserved()
        {
            await using var command = Procedure("dbo.sp_GetExportDispatchBatch");
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token))
            {
                if (reader.GetGuid(0) == requestId)
                    return true;
            }
            return false;
        }

        Task<object?> Claim(Guid lease) => Scalar("dbo.sp_ClaimExportRequest",
            ("@RequestId", requestId), ("@UserId", userId), ("@ExecutionId", lease));

        Task<object?> Complete(Guid lease) => Scalar("dbo.sp_CompleteExportRequest",
            ("@RequestId", requestId), ("@ExecutionId", lease), ("@Status", "Completed"),
            ("@FilePath", fileName), ("@FileName", fileName));

        async Task ExpireReservationAndLease()
        {
            await using var command = connection.CreateCommand();
            command.CommandText = """
                UPDATE dbo.ExportRequests
                SET DispatchAfter = DATEADD(SECOND,-1,SYSUTCDATETIME()),
                    LeaseUntil = DATEADD(SECOND,-1,SYSUTCDATETIME())
                WHERE RequestId = @RequestId;
                """;
            command.Parameters.AddWithValue("@RequestId", requestId);
            await command.ExecuteNonQueryAsync(token);
        }

        try
        {
            var parameters = new List<(string, object)>
            {
                ("@RequestId", requestId), ("@UserId", userId), ("@TableKey", "WeatherForecasts")
            };
            if (format is not null)
                parameters.Add(("@Format", format));
            if (traceParent is not null)
                parameters.Add(("@TraceParent", traceParent));
            Assert.Equal("CREATED", await Scalar("dbo.sp_CreateExportRequest", parameters.ToArray()));
            // Simulated API enqueue failure: only the DB intent has been persisted.
            Assert.True(await Reserved());
            Assert.False(await Reserved());
            await ExpireReservationAndLease(); // Simulated dispatch crash after reservation.
            Assert.True(await Reserved());
            Assert.Equal(1, await Claim(firstLease));
            Assert.Equal(0, await Claim(Guid.NewGuid()));

            await ExpireReservationAndLease(); // Simulated process termination before completion.
            Assert.True(await Reserved());
            Assert.Equal(1, await Claim(recoveredLease));
            Assert.Equal(0, await Complete(firstLease)); // Old process must never overwrite recovery.
            Assert.Equal(1, await Complete(recoveredLease));
            Assert.Equal(0, await Complete(recoveredLease));
            Assert.Equal(0, await Claim(Guid.NewGuid()));
            Assert.False(await Reserved());

            await using var get = Procedure("dbo.sp_GetExportRequest",
                ("@RequestId", requestId), ("@UserId", userId));
            await using var record = await get.ExecuteReaderAsync(token);
            Assert.True(await record.ReadAsync(token));
            Assert.Equal("Completed", record.GetString(record.GetOrdinal("Status")));
            Assert.Equal(fileName, record.GetString(record.GetOrdinal("FileName")));
            Assert.Equal(format ?? "csv", record.GetString(record.GetOrdinal("Format")));
            var traceOrdinal=record.GetOrdinal("TraceParent");
            Assert.Equal(expectedTraceParent,record.IsDBNull(traceOrdinal)? null : record.GetString(traceOrdinal));
            Assert.True(record.GetDateTime(record.GetOrdinal("ExpiresAt")) > DateTime.UtcNow);
        }
        finally
        {
            await using var cleanup = connection.CreateCommand();
            cleanup.CommandText = "DELETE FROM dbo.ExportRequests WHERE RequestId = @RequestId";
            cleanup.Parameters.AddWithValue("@RequestId", requestId);
            await cleanup.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    [Fact(Skip = "Requires the isolated live integration service.", SkipUnless = nameof(LiveServicesEnabled))]
    [Trait("Category", "LiveIntegration")]
    public async Task ConcurrentCreatesCannotExceedActiveUserQuota()
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        var token = TestContext.Current.CancellationToken;
        var userId = Random.Shared.Next(1_000_000, int.MaxValue);
        var requests = Enumerable.Range(0, 6).Select(_ => Guid.NewGuid()).ToArray();

        async Task<string?> Create(Guid request)
        {
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(token);
            await using var command = connection.CreateCommand();
            command.CommandType = CommandType.StoredProcedure;
            command.CommandText = "dbo.sp_CreateExportRequest";
            command.Parameters.AddWithValue("@RequestId", request);
            command.Parameters.AddWithValue("@UserId", userId);
            command.Parameters.AddWithValue("@TableKey", "WeatherForecasts");
            return (string?)await command.ExecuteScalarAsync(token);
        }

        try
        {
            var results = await Task.WhenAll(requests.Select(Create));
            Assert.Equal(3, results.Count(outcome => outcome == "CREATED"));
            Assert.Equal(3, results.Count(outcome => outcome == "QUOTA"));
        }
        finally
        {
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(CancellationToken.None);
            await using var cleanup = connection.CreateCommand();
            cleanup.CommandText = "DELETE FROM dbo.ExportRequests WHERE UserId = @UserId";
            cleanup.Parameters.AddWithValue("@UserId", userId);
            await cleanup.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

}
