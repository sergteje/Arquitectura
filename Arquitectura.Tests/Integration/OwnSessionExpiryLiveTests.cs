using System.Data;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Modules.Auth.Contracts;
using Xunit;

namespace Arquitectura.Tests.Integration;

public sealed partial class AuthLifecycleLiveTests
{
    [Theory(Skip = "Requires disposable SQL and Redis services.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "AuthLive")]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task OwnSessionAdministration_BlockedRowExpiresBeforeAuthorization(bool revoke, bool blockTarget)
    {
        var ct = TestContext.Current.CancellationToken;
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("RateLimiting:PermitLimit", "1000");
            builder.UseSetting("RateLimiting:auth:PermitLimit", "1000");
        });
        using var client = factory.CreateClient();
        var email = $"expiry-sessions-{Guid.NewGuid():N}@example.invalid";
        var password = Guid.NewGuid().ToString();
        using var registration = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(email,password,"Expiry","Fixture"),ct);
        registration.StatusCode.Should().Be(HttpStatusCode.Created);
        var account = await registration.Content.ReadFromJsonAsync<AuthResponse>(ct);
        Assert.NotNull(account);
        using var otherLogin = await client.PostAsJsonAsync("/api/auth/login",new LoginRequest(email,password),ct);
        otherLogin.StatusCode.Should().Be(HttpStatusCode.OK);
        var other = await otherLogin.Content.ReadFromJsonAsync<AuthResponse>(ct);
        Assert.NotNull(other);
        var actorSid=SessionId(account.AccessToken);
        var targetSid=SessionId(other.AccessToken);

        var connectionString=Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        await using var blockerConnection=new SqlConnection(connectionString);
        await using var observer=new SqlConnection(connectionString);
        await using var challengeConnection=new SqlConnection(connectionString);
        await blockerConnection.OpenAsync(ct);
        await observer.OpenAsync(ct);
        await challengeConnection.OpenAsync(ct);

        // A committed deadline on the actor exists before the independent row
        // lock. The user row remains unlocked so the old procedure could sample
        // @Now while waiting for a blocked current or target session row.
        DateTime deadline;
        await using(var setup=observer.CreateCommand())
        {
            setup.CommandText="""
                UPDATE dbo.UserSessions SET ExpiresAt=DATEADD(SECOND,5,SYSUTCDATETIME())
                OUTPUT inserted.ExpiresAt WHERE UserId=@user AND SessionId=@sid
                """;
            setup.Parameters.Add("@user",SqlDbType.Int).Value=account.User.Id;
            setup.Parameters.Add("@sid",SqlDbType.UniqueIdentifier).Value=actorSid;
            deadline=(DateTime)(await setup.ExecuteScalarAsync(ct))!;
        }

        var blockedSid=blockTarget?targetSid:actorSid;
        DateTime blockedExpiry;
        await using(var read=observer.CreateCommand())
        {
            read.CommandText="SELECT ExpiresAt FROM dbo.UserSessions WHERE UserId=@user AND SessionId=@sid";
            read.Parameters.Add("@user",SqlDbType.Int).Value=account.User.Id;
            read.Parameters.Add("@sid",SqlDbType.UniqueIdentifier).Value=blockedSid;
            blockedExpiry=(DateTime)(await read.ExecuteScalarAsync(ct))!;
        }

        await using var blocker=(SqlTransaction)await blockerConnection.BeginTransactionAsync(ct);
        await using(var hold=blockerConnection.CreateCommand())
        {
            hold.Transaction=blocker;
            hold.CommandText="""
                SELECT SessionId FROM dbo.UserSessions WITH (XLOCK,HOLDLOCK,ROWLOCK,INDEX(PK_UserSessions))
                    WHERE SessionId=@sid;
                SELECT SessionId FROM dbo.UserSessions WITH (XLOCK,HOLDLOCK,ROWLOCK,INDEX(IX_UserSessions_UserId_ExpiresAt))
                    WHERE UserId=@user AND ExpiresAt=@blockedExpiry AND SessionId=@sid;
                """;
            hold.Parameters.Add("@sid",SqlDbType.UniqueIdentifier).Value=blockedSid;
            hold.Parameters.Add("@blockedExpiry",SqlDbType.DateTime2).Value=blockedExpiry;
            hold.Parameters.Add("@user",SqlDbType.Int).Value=account.User.Id;
            await hold.ExecuteNonQueryAsync(ct);
        }

        await using var challenge=challengeConnection.CreateCommand();
        challenge.CommandType=CommandType.StoredProcedure;
        challenge.CommandText=revoke?"dbo.sp_User_RevokeSessions":"dbo.sp_User_ListSessions";
        challenge.CommandTimeout=20;
        challenge.Parameters.Add("@UserId",SqlDbType.Int).Value=account.User.Id;
        challenge.Parameters.Add("@CurrentSessionId",SqlDbType.UniqueIdentifier).Value=actorSid;
        if(revoke)
        {
            challenge.Parameters.Add("@Mode",SqlDbType.TinyInt).Value=blockTarget?1:3;
            challenge.Parameters.Add("@TargetSessionId",SqlDbType.UniqueIdentifier).Value=blockTarget?targetSid:DBNull.Value;
        }

        var pending=challenge.ExecuteReaderAsync(ct);
        try
        {
            // Prove the actual SQL request is blocked while the actor is still
            // live, then wait using SQL's clock and a bounded polling budget.
            await WaitForSqlBlockBeforeExpiry(observer,challengeConnection.ServerProcessId,
                blockerConnection.ServerProcessId,deadline,ct);
            await WaitForSqlDeadline(observer,deadline,ct);
            pending.IsCompleted.Should().BeFalse("the independent row lock is still held");
        }
        finally
        {
            await blocker.RollbackAsync(CancellationToken.None);
        }

        await using(var result=await pending)
        {
            if(revoke)
            {
                (await result.ReadAsync(ct)).Should().BeTrue();
                result.GetInt32(0).Should().Be(0,"the signed actor expired before the locked mutation could authorize");
            }
            else (await result.ReadAsync(ct)).Should().BeFalse("expired actors may not list session metadata");
        }

        using var otherRefresh=await client.PostAsJsonAsync("/api/auth/refresh",new RefreshTokenRequest(other.RefreshToken),ct);
        otherRefresh.StatusCode.Should().Be(HttpStatusCode.OK,"a stale actor may not revoke another live session");
    }

    private static async Task WaitForSqlBlockBeforeExpiry(SqlConnection observer,int challengedSpid,int blockerSpid,DateTime deadline,CancellationToken ct)
    {
        var clock=Stopwatch.StartNew();
        await using var check=observer.CreateCommand();
        check.CommandText="""
            SELECT CAST(CASE WHEN SYSUTCDATETIME()<@deadline AND EXISTS(
                SELECT 1 FROM sys.dm_exec_requests WHERE session_id=@challenge
                    AND blocking_session_id=@blocker AND wait_type LIKE 'LCK_M_%')
                THEN 1 ELSE 0 END AS BIT)
            """;
        check.Parameters.Add("@challenge",SqlDbType.Int).Value=challengedSpid;
        check.Parameters.Add("@blocker",SqlDbType.Int).Value=blockerSpid;
        check.Parameters.Add("@deadline",SqlDbType.DateTime2).Value=deadline;
        while(clock.Elapsed<TimeSpan.FromSeconds(4))
        {
            if((bool)(await check.ExecuteScalarAsync(ct))!) return;
            await Task.Delay(50,ct);
        }
        Assert.Fail("The fixture must observe the exact challenged SQL request blocked before the deadline.");
    }

    private static async Task WaitForSqlDeadline(SqlConnection observer,DateTime deadline,CancellationToken ct)
    {
        var clock=Stopwatch.StartNew();
        await using var check=observer.CreateCommand();
        check.CommandText="SELECT CAST(CASE WHEN SYSUTCDATETIME()>=@deadline THEN 1 ELSE 0 END AS BIT)";
        check.Parameters.Add("@deadline",SqlDbType.DateTime2).Value=deadline;
        while(clock.Elapsed<TimeSpan.FromSeconds(7))
        {
            if((bool)(await check.ExecuteScalarAsync(ct))!) return;
            await Task.Delay(50,ct);
        }
        Assert.Fail("The disposable SQL deadline did not arrive within its bounded fixture budget.");
    }
}
