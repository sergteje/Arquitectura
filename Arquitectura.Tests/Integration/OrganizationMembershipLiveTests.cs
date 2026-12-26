using System.Data;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Modules.Auth.Contracts;
using Modules.Organizations.Contracts;
using Xunit;

namespace Arquitectura.Tests.Integration;

public sealed class OrganizationMembershipLiveTests
{
    public static bool Enabled => Environment.GetEnvironmentVariable("RUN_AUTH_INTEGRATION") == "1";

    [Fact(Skip = "Requires disposable SQL and Redis services.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "AuthLive")]
    public async Task ScopeIsExplicitAndChecksActiveMembershipOnEveryHttpRequest()
    {
        var token = TestContext.Current.CancellationToken;
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            // Production middleware posture in isolated CI only. No production service is used.
            builder.UseEnvironment("Production");
            builder.UseSetting("ApiKey:Key", Guid.NewGuid().ToString("N"));
            builder.UseSetting("Jobs:Api:Key", Guid.NewGuid().ToString("N"));
            builder.UseSetting("Jobs:Api:Enabled", "true");
            builder.UseSetting("Jwt:AccessTokenMinutes", "15");
            builder.UseSetting("RateLimiting:read:PermitLimit", "1000");
            builder.UseSetting("RateLimiting:auth:PermitLimit", "1000");
        });
        using var a = factory.CreateClient();
        using var b = factory.CreateClient();
        using var anonymous = factory.CreateClient();

        var userA = await Register(a, token);
        var userB = await Register(b, token);

        (await Memberships(a, token)).Should().BeEmpty();
        (await Memberships(b, token)).Should().BeEmpty();
        using (var unauthenticated = await anonymous.GetAsync("/api/organizations", token))
            unauthenticated.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(token);
        long organizationA = 0, organizationB = 0;
        try
        {
            organizationA = await AddOrganization(connection, token);
            organizationB = await AddOrganization(connection, token);
            await Execute(connection, "INSERT dbo.OrganizationMemberships VALUES(@org,@user,1)",
                organizationA, userA, token);
            await Execute(connection, "INSERT dbo.OrganizationMemberships VALUES(@org,@user,1)",
                organizationB, userB, token);

            (await Memberships(a, token)).Select(x => x.OrganizationId).Should().Equal(organizationA.ToString());
            (await Memberships(b, token)).Select(x => x.OrganizationId).Should().Equal(organizationB.ToString());

            await Resolves(a, organizationA, token);
            await Resolves(b, organizationB, token);
            await Denied(a, organizationB, token);
            await Denied(b, organizationA, token);
            await Denied(a, long.MaxValue, token); // nonexistent identity indistinguishable from nonmembership

            using (var spoof = new HttpRequestMessage(HttpMethod.Get, $"/api/organizations/{organizationB}/context?userId={userB}"))
            {
                spoof.Headers.Add("X-User-Id", userB.ToString());
                spoof.Headers.Add("X-Organization-Id", organizationB.ToString());
                using var result = await a.SendAsync(spoof, token);
                await AssertUnavailable(result, token);
            }

            using (var noBearer = await anonymous.GetAsync(Context(organizationA), token))
                noBearer.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            using (var noScope = await a.GetAsync("/api/organizations/context", token))
                noScope.StatusCode.Should().Be(HttpStatusCode.NotFound);
            using (var zeroScope = await a.GetAsync(Context(0), token))
                zeroScope.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            using (var negativeScope = await a.GetAsync(Context(-1), token))
                negativeScope.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            // Revoke while the original bearer is still valid; no cached grant may survive.
            await Execute(connection, "UPDATE dbo.OrganizationMemberships SET IsActive=0 WHERE OrganizationId=@org AND UserId=@user",
                organizationA, userA, token);
            await Denied(a, organizationA, token);
            (await Memberships(a, token)).Should().BeEmpty();

            await Execute(connection, "UPDATE dbo.Organizations SET IsActive=0 WHERE Id=@org", organizationB, userB, token);
            await Denied(b, organizationB, token);
            (await Memberships(b, token)).Should().BeEmpty();

            await Execute(connection, "UPDATE dbo.Organizations SET IsActive=1 WHERE Id=@org", organizationB, userB, token);
            await Resolves(b, organizationB, token);
            await Execute(connection, "UPDATE dbo.Users SET IsActive=0 WHERE Id=@user", organizationB, userB, token);
            using (var inactiveActor = await b.GetAsync(Context(organizationB), token))
                inactiveActor.StatusCode.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.Unauthorized);

            // The browser route exception does not authorize an unrelated machine endpoint.
            using (var machine = await a.GetAsync("/api/jobs/stats", token))
                machine.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
        finally
        {
            foreach (var organization in new[] { organizationA, organizationB }.Where(id => id > 0))
            {
                await Execute(connection, "DELETE dbo.OrganizationMemberships WHERE OrganizationId=@org; DELETE dbo.Organizations WHERE Id=@org",
                    organization, 0, token);
            }
        }
    }

    private static async Task<int> Register(HttpClient client, CancellationToken token)
    {
        var email = $"org-lab-{Guid.NewGuid():N}@example.invalid";
        var password = Guid.NewGuid().ToString("N") + "Aa1!";
        using var response = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(email, password, "Organization", "Fixture"), token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(token);
        Assert.NotNull(auth);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return auth.User.Id;
    }

    private static async Task<long> AddOrganization(SqlConnection connection, CancellationToken token)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT dbo.Organizations(Name,IsActive) OUTPUT INSERTED.Id VALUES(@name,1)";
        command.Parameters.Add("@name", SqlDbType.NVarChar, 200).Value = $"Fixture-{Guid.NewGuid():N}";
        return (long)(await command.ExecuteScalarAsync(token))!;
    }

    private static async Task Execute(SqlConnection connection, string sql, long organizationId, int userId, CancellationToken token)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.Add("@org", SqlDbType.BigInt).Value = organizationId;
        command.Parameters.Add("@user", SqlDbType.Int).Value = userId;
        await command.ExecuteNonQueryAsync(token);
    }

    private static string Context(long organization) => $"/api/organizations/{organization}/context";

    private static async Task<List<OrganizationMembershipDto>> Memberships(HttpClient client, CancellationToken token)
    {
        using var response = await client.GetAsync("/api/organizations", token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<List<OrganizationMembershipDto>>(token))!;
    }

    private static async Task Resolves(HttpClient client, long organization, CancellationToken token)
    {
        using var response = await client.GetAsync(Context(organization), token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var value = await response.Content.ReadFromJsonAsync<OrganizationContextDto>(token);
        value!.OrganizationId.Should().Be(organization.ToString());
    }

    private static async Task Denied(HttpClient client, long organization, CancellationToken token)
    {
        using var response = await client.GetAsync(Context(organization), token);
        await AssertUnavailable(response, token);
    }

    private static async Task AssertUnavailable(HttpResponseMessage response, CancellationToken token)
    {
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
        body.RootElement.GetProperty("code").GetString().Should().Be("ORGANIZATION_NOT_FOUND");
    }
}
