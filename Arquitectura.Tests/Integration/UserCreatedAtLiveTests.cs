using System.Data;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Modules.Auth.Contracts;
using Modules.Auth.Persistence;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Integration;

public sealed class UserCreatedAtLiveTests
{
    public static bool Enabled => Environment.GetEnvironmentVariable("RUN_AUTH_INTEGRATION") == "1";

    [Fact(Skip = "Requires disposable SQL and Redis services.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "AuthLive")]
    public async Task RegistrationPersistsProspectiveUtcDefault_AndRepositoryReadsExactDatabaseValue()
    {
        var token = TestContext.Current.CancellationToken;
        await using var connection = await OpenAsync(token);
        await using (var metadata = connection.CreateCommand())
        {
            metadata.CommandText = """
                SELECT TYPE_NAME(c.user_type_id), c.is_nullable, dc.definition
                FROM sys.columns c JOIN sys.default_constraints dc ON dc.object_id=c.default_object_id
                WHERE c.object_id=OBJECT_ID('dbo.Users') AND c.name='CreatedAt'
                """;
            await using var reader = await metadata.ExecuteReaderAsync(token);
            (await reader.ReadAsync(token)).Should().BeTrue();
            reader.GetString(0).Should().Be("datetime");
            reader.GetBoolean(1).Should().BeTrue();
            reader.GetString(2).Replace("(", "").Replace(")", "").Trim()
                .Should().BeEquivalentTo("SYSUTCDATETIME");
            (await reader.ReadAsync(token)).Should().BeFalse();
        }

        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder => builder.UseEnvironment("Development"));
        using var client = factory.CreateClient();
        var email = $"utc-created-{Guid.NewGuid():N}@example.invalid";
        var password = Guid.NewGuid().ToString("N") + "Aa1!";
        var before = await DatabaseUtcAsync(connection, token);
        using var registration = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(email, password, "UTC", "Fixture"), token);
        registration.StatusCode.Should().Be(HttpStatusCode.Created);
        var account = await registration.Content.ReadFromJsonAsync<AuthResponse>(token);
        Assert.NotNull(account);
        var after = await DatabaseUtcAsync(connection, token);

        var stored = await ReadCreatedAtAsync(connection, account.User.Id, token);
        Assert.NotNull(stored);
        stored.Value.Should().BeOnOrAfter(before).And.BeOnOrBefore(after);
        stored.Value.Kind.Should().Be(DateTimeKind.Unspecified); // DATETIME cannot encode zone metadata.

        using var scope = factory.Services.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        var byId = (await repository.GetByIdAsync(account.User.Id, token)).ShouldSucceed();
        var byEmail = (await repository.GetByEmailAsync(email, token)).ShouldSucceed();
        byId.CreatedAt.Should().Be(stored.Value);
        byEmail.CreatedAt.Should().Be(stored.Value);
        byId.CreatedAt.Kind.Should().Be(DateTimeKind.Unspecified);
        byEmail.CreatedAt.Kind.Should().Be(DateTimeKind.Unspecified);

        // Exercise the real authenticated endpoint with the issued signed token.
        using var sessionRequest = new HttpRequestMessage(HttpMethod.Get, "/api/auth/sessions");
        sessionRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", account.AccessToken);
        using var sessions = await client.SendAsync(sessionRequest, token);
        sessions.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact(Skip = "Requires disposable SQL and Redis services.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "AuthLive")]
    public async Task LegacyNullAndHistoricalDate_AreNotRewrittenOrRelabeledByReads()
    {
        var token = TestContext.Current.CancellationToken;
        await using var connection = await OpenAsync(token);
        var suffix = Guid.NewGuid().ToString("N");
        var unknownEmail = $"utc-legacy-null-{suffix}@example.invalid";
        var historicalEmail = $"utc-legacy-date-{suffix}@example.invalid";
        var historical = new DateTime(2001, 2, 3, 4, 5, 6, 997, DateTimeKind.Unspecified);
        var unknownId = await InsertLegacyAsync(connection, unknownEmail, null, token);
        var historicalId = await InsertLegacyAsync(connection, historicalEmail, historical, token);

        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder => builder.UseEnvironment("Development"));
        using var scope = factory.Services.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        var oldById = (await repository.GetByIdAsync(historicalId, token)).ShouldSucceed();
        var oldByEmail = (await repository.GetByEmailAsync(historicalEmail, token)).ShouldSucceed();
        oldById.CreatedAt.Should().Be(historical);
        oldByEmail.CreatedAt.Should().Be(historical);
        oldById.CreatedAt.Kind.Should().Be(DateTimeKind.Unspecified);
        oldByEmail.CreatedAt.Kind.Should().Be(DateTimeKind.Unspecified);

        // Characterize the existing non-nullable CLR compatibility fallback. It is
        // NOT the persisted creation instant and is not exposed by the Auth DTO.
        var before = DateTime.UtcNow;
        var unknownById = (await repository.GetByIdAsync(unknownId, token)).ShouldSucceed();
        var unknownByEmail = (await repository.GetByEmailAsync(unknownEmail, token)).ShouldSucceed();
        var after = DateTime.UtcNow;
        unknownById.CreatedAt.Should().BeOnOrAfter(before).And.BeOnOrBefore(after);
        unknownByEmail.CreatedAt.Should().BeOnOrAfter(before).And.BeOnOrBefore(after);
        unknownById.CreatedAt.Kind.Should().Be(DateTimeKind.Utc);
        unknownByEmail.CreatedAt.Kind.Should().Be(DateTimeKind.Utc);
        (await ReadCreatedAtAsync(connection, unknownId, token)).Should().BeNull();
        (await ReadCreatedAtAsync(connection, historicalId, token)).Should().Be(historical);
    }

    private static async Task<SqlConnection> OpenAsync(CancellationToken token)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(token);
        return connection;
    }

    private static async Task<DateTime> DatabaseUtcAsync(SqlConnection connection, CancellationToken token)
    {
        await using var command = connection.CreateCommand();
        // Compare values at the same precision as dbo.Users.CreatedAt.
        command.CommandText = "SELECT CONVERT(datetime,SYSUTCDATETIME())";
        return (DateTime)(await command.ExecuteScalarAsync(token))!;
    }

    private static async Task<DateTime?> ReadCreatedAtAsync(SqlConnection connection, int id, CancellationToken token)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT CreatedAt FROM dbo.Users WHERE Id=@id";
        command.Parameters.Add("@id", SqlDbType.Int).Value = id;
        var value = await command.ExecuteScalarAsync(token);
        value.Should().NotBeNull(); // Missing row is not a legacy NULL.
        return value is DBNull ? null : (DateTime)value!;
    }

    private static async Task<int> InsertLegacyAsync(SqlConnection connection, string email, DateTime? timestamp, CancellationToken token)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT dbo.Users(Email, PasswordHash, FirstName, LastName, CreatedAt)
            OUTPUT INSERTED.Id VALUES (@email,'fixture','Legacy','Fixture',@createdAt)
            """;
        command.Parameters.Add("@email", SqlDbType.NVarChar, 255).Value = email;
        command.Parameters.Add("@createdAt", SqlDbType.DateTime).Value = (object?)timestamp ?? DBNull.Value;
        return (int)(await command.ExecuteScalarAsync(token))!;
    }
}
