using System.Data;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Modules.Auth.Contracts;
using Modules.Auth.Features.Auth;
using Modules.Auth.Services;
using Xunit;

namespace Arquitectura.Tests.Integration;

// Exact row-lock/SQL-clock regression for the five confirmed expiry races.
public sealed partial class AuthLifecycleLiveTests
{
    [Theory(Skip="Requires disposable SQL and Redis services.",SkipUnless=nameof(Enabled))]
    [Trait("Category","AuthLive")]
    [InlineData("rotate")]
    [InlineData("change")]
    [InlineData("issueVerify")]
    [InlineData("reset")]
    [InlineData("verify")]
    public async Task CredentialExpiry_IsRecheckedAfterBlockedDatabaseRow(string operation)
    {
        var ct=TestContext.Current.CancellationToken;
        using var root=new WebApplicationFactory<global::Program>();
        using var factory=root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("RateLimiting:PermitLimit","1000");
            builder.UseSetting("RateLimiting:auth:PermitLimit","1000");
        });
        using var client=factory.CreateClient();
        var email=$"expiry-audit-{Guid.NewGuid():N}@example.invalid";
        var password=Guid.NewGuid().ToString();
        using var registration=await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(email,password,"Expiry","Fixture"),ct);
        registration.StatusCode.Should().Be(HttpStatusCode.Created);
        var account=await registration.Content.ReadFromJsonAsync<AuthResponse>(ct);
        Assert.NotNull(account);
        var sid=SessionId(account.AccessToken);
        var tokenHash=AccountToken.Hash(AccountToken.Generate());
        var nextPasswordHash=PasswordHasher.Hash(Guid.NewGuid().ToString());
        var accountToken=operation is "reset" or "verify";
        byte purpose=operation=="reset"?(byte)1:(byte)2;

        var connectionString=Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        await using var blockerConnection=new SqlConnection(connectionString);
        await using var observer=new SqlConnection(connectionString);
        await using var challengeConnection=new SqlConnection(connectionString);
        await blockerConnection.OpenAsync(ct);
        await observer.OpenAsync(ct);
        await challengeConnection.OpenAsync(ct);

        if(accountToken)
        {
            await using var issue=observer.CreateCommand();
            issue.CommandType=CommandType.StoredProcedure;
            issue.CommandText="dbo.sp_User_IssueAccountToken";
            issue.Parameters.Add("@Purpose",SqlDbType.TinyInt).Value=purpose;
            issue.Parameters.Add("@TokenHash",SqlDbType.NVarChar,71).Value=tokenHash;
            issue.Parameters.Add("@Email",SqlDbType.NVarChar,255).Value=email;
            issue.Parameters.Add("@UserId",SqlDbType.Int).Value=account.User.Id;
            issue.Parameters.Add("@SessionId",SqlDbType.UniqueIdentifier).Value=sid;
            Assert.True(await issue.ExecuteScalarAsync(ct) is string,"synthetic account token must be issued");
        }

        string refreshHash;
        string expectedPasswordHash;
        await using(var read=observer.CreateCommand())
        {
            read.CommandText="SELECT RefreshTokenHash FROM dbo.UserSessions WHERE UserId=@id AND SessionId=@sid";
            read.Parameters.Add("@id",SqlDbType.Int).Value=account.User.Id;
            read.Parameters.Add("@sid",SqlDbType.UniqueIdentifier).Value=sid;
            refreshHash=(string)(await read.ExecuteScalarAsync(ct))!;
        }
        await using(var read=observer.CreateCommand())
        {
            read.CommandText="SELECT PasswordHash FROM dbo.Users WHERE Id=@id";
            read.Parameters.Add("@id",SqlDbType.Int).Value=account.User.Id;
            expectedPasswordHash=(string)(await read.ExecuteScalarAsync(ct))!;
        }

        DateTime deadline;
        await using(var expire=observer.CreateCommand())
        {
            expire.CommandText=accountToken
                ?"UPDATE dbo.UserAccountTokens SET ExpiresAt=DATEADD(SECOND,5,SYSUTCDATETIME()) OUTPUT inserted.ExpiresAt WHERE UserId=@id AND Purpose=@purpose"
                :"UPDATE dbo.UserSessions SET ExpiresAt=DATEADD(SECOND,5,SYSUTCDATETIME()) OUTPUT inserted.ExpiresAt WHERE UserId=@id AND SessionId=@sid";
            expire.Parameters.Add("@id",SqlDbType.Int).Value=account.User.Id;
            expire.Parameters.Add("@purpose",SqlDbType.TinyInt).Value=purpose;
            expire.Parameters.Add("@sid",SqlDbType.UniqueIdentifier).Value=sid;
            deadline=(DateTime)(await expire.ExecuteScalarAsync(ct))!;
        }

        await using var blocker=(SqlTransaction)await blockerConnection.BeginTransactionAsync(ct);
        await using(var hold=blockerConnection.CreateCommand())
        {
            hold.Transaction=blocker;
            hold.CommandText=accountToken?"""
                SELECT UserId FROM dbo.UserAccountTokens WITH (XLOCK,HOLDLOCK,ROWLOCK,INDEX(PK_UserAccountTokens))
                    WHERE UserId=@id AND Purpose=@purpose;
                SELECT UserId FROM dbo.UserAccountTokens WITH (XLOCK,HOLDLOCK,ROWLOCK,INDEX(UQ_UserAccountTokens_TokenHash))
                    WHERE TokenHash=@token;
                """:"""
                SELECT SessionId FROM dbo.UserSessions WITH (XLOCK,HOLDLOCK,ROWLOCK,INDEX(PK_UserSessions))
                    WHERE SessionId=@sid;
                SELECT SessionId FROM dbo.UserSessions WITH (XLOCK,HOLDLOCK,ROWLOCK,INDEX(IX_UserSessions_UserId_ExpiresAt))
                    WHERE UserId=@id AND ExpiresAt=@deadline AND SessionId=@sid;
                SELECT SessionId FROM dbo.UserSessions WITH (XLOCK,HOLDLOCK,ROWLOCK,INDEX(UQ_UserSessions_RefreshTokenHash))
                    WHERE RefreshTokenHash=@refresh;
                """;
            hold.Parameters.Add("@id",SqlDbType.Int).Value=account.User.Id;
            hold.Parameters.Add("@purpose",SqlDbType.TinyInt).Value=purpose;
            hold.Parameters.Add("@token",SqlDbType.NVarChar,71).Value=tokenHash;
            hold.Parameters.Add("@sid",SqlDbType.UniqueIdentifier).Value=sid;
            hold.Parameters.Add("@deadline",SqlDbType.DateTime2).Value=deadline;
            hold.Parameters.Add("@refresh",SqlDbType.NVarChar,71).Value=refreshHash;
            await hold.ExecuteNonQueryAsync(ct);
        }

        await using var challenge=challengeConnection.CreateCommand();
        challenge.CommandType=CommandType.StoredProcedure;
        challenge.CommandTimeout=20;
        switch(operation)
        {
            case "rotate":
                challenge.CommandText="dbo.sp_User_RotateRefreshToken";
                challenge.Parameters.Add("@OldHash",SqlDbType.NVarChar,71).Value=refreshHash;
                challenge.Parameters.Add("@NewHash",SqlDbType.NVarChar,71).Value=AccountToken.Hash(AccountToken.Generate());
                challenge.Parameters.Add("@ExpiresAt",SqlDbType.DateTime2).Value=DateTime.UtcNow.AddDays(1);
                break;
            case "change":
                challenge.CommandText="dbo.sp_User_ChangePassword";
                challenge.Parameters.Add("@UserId",SqlDbType.Int).Value=account.User.Id;
                challenge.Parameters.Add("@SessionId",SqlDbType.UniqueIdentifier).Value=sid;
                challenge.Parameters.Add("@ExpectedPasswordHash",SqlDbType.NVarChar,500).Value=expectedPasswordHash;
                challenge.Parameters.Add("@PasswordHash",SqlDbType.NVarChar,500).Value=nextPasswordHash;
                break;
            case "issueVerify":
                challenge.CommandText="dbo.sp_User_IssueAccountToken";
                challenge.Parameters.Add("@Purpose",SqlDbType.TinyInt).Value=(byte)2;
                challenge.Parameters.Add("@TokenHash",SqlDbType.NVarChar,71).Value=tokenHash;
                challenge.Parameters.Add("@UserId",SqlDbType.Int).Value=account.User.Id;
                challenge.Parameters.Add("@SessionId",SqlDbType.UniqueIdentifier).Value=sid;
                break;
            case "reset":
                challenge.CommandText="dbo.sp_User_ResetPassword";
                challenge.Parameters.Add("@TokenHash",SqlDbType.NVarChar,71).Value=tokenHash;
                challenge.Parameters.Add("@PasswordHash",SqlDbType.NVarChar,500).Value=nextPasswordHash;
                break;
            default:
                challenge.CommandText="dbo.sp_User_VerifyEmail";
                challenge.Parameters.Add("@TokenHash",SqlDbType.NVarChar,71).Value=tokenHash;
                break;
        }

        var pending=challenge.ExecuteReaderAsync(ct);
        try
        {
            await using var check=observer.CreateCommand();
            check.CommandText="""
                SELECT CAST(CASE WHEN SYSUTCDATETIME()<@deadline AND EXISTS(
                    SELECT 1 FROM sys.dm_exec_requests WHERE session_id=@challenge
                        AND blocking_session_id=@blocker AND wait_type LIKE 'LCK_M_%')
                    THEN 1 ELSE 0 END AS BIT)
                """;
            check.Parameters.Add("@challenge",SqlDbType.Int).Value=challengeConnection.ServerProcessId;
            check.Parameters.Add("@blocker",SqlDbType.Int).Value=blockerConnection.ServerProcessId;
            check.Parameters.Add("@deadline",SqlDbType.DateTime2).Value=deadline;
            var bounded=Stopwatch.StartNew();
            var blocked=false;
            while(bounded.Elapsed<TimeSpan.FromSeconds(4))
            {
                if((bool)(await check.ExecuteScalarAsync(ct))!) { blocked=true;break; }
                await Task.Delay(50,ct);
            }
            Assert.True(blocked,"fixture requires proving the exact request blocked before the credential deadline");

            check.CommandText="SELECT CAST(CASE WHEN SYSUTCDATETIME()>=@deadline THEN 1 ELSE 0 END AS BIT)";
            bounded.Restart();
            var expired=false;
            while(bounded.Elapsed<TimeSpan.FromSeconds(7))
            {
                if((bool)(await check.ExecuteScalarAsync(ct))!) { expired=true;break; }
                await Task.Delay(50,ct);
            }
            Assert.True(expired,"SQL deadline must pass while the row is still blocked");
            pending.IsCompleted.Should().BeFalse("credential row remains independently locked");
        }
        finally
        {
            await blocker.RollbackAsync(CancellationToken.None);
        }

        await using(var result=await pending)
        {
            if(operation is "rotate" or "issueVerify")
                (await result.ReadAsync(ct)).Should().BeFalse($"{operation} must not accept a credential after its blocked row expired");
            else
            {
                (await result.ReadAsync(ct)).Should().BeTrue();
                result.GetInt32(0).Should().Be(0,$"{operation} must not accept a credential after its blocked row expired");
            }
        }

        // Rejection cannot rotate, change, confirm, issue or consume anything.
        // Compare private hashes in SQL and assert only the boolean result.
        await using var unchanged=observer.CreateCommand();
        unchanged.CommandText="""
            SELECT CAST(CASE WHEN EXISTS(SELECT 1 FROM dbo.Users
                WHERE Id=@id AND PasswordHash COLLATE Latin1_General_100_BIN2=@passwordHash AND EmailConfirmed=0)
                AND EXISTS(SELECT 1 FROM dbo.UserSessions
                    WHERE UserId=@id AND SessionId=@sid AND RefreshTokenHash=@refreshHash)
                AND ((@accountToken=1 AND EXISTS(SELECT 1 FROM dbo.UserAccountTokens
                    WHERE UserId=@id AND Purpose=@purpose AND TokenHash=@tokenHash))
                    OR (@accountToken=0 AND NOT EXISTS(SELECT 1 FROM dbo.UserAccountTokens WHERE UserId=@id)))
                THEN 1 ELSE 0 END AS BIT)
            """;
        unchanged.Parameters.Add("@id",SqlDbType.Int).Value=account.User.Id;
        unchanged.Parameters.Add("@passwordHash",SqlDbType.NVarChar,500).Value=expectedPasswordHash;
        unchanged.Parameters.Add("@sid",SqlDbType.UniqueIdentifier).Value=sid;
        unchanged.Parameters.Add("@refreshHash",SqlDbType.NVarChar,71).Value=refreshHash;
        unchanged.Parameters.Add("@accountToken",SqlDbType.Bit).Value=accountToken;
        unchanged.Parameters.Add("@purpose",SqlDbType.TinyInt).Value=purpose;
        unchanged.Parameters.Add("@tokenHash",SqlDbType.NVarChar,71).Value=tokenHash;
        Assert.True((bool)(await unchanged.ExecuteScalarAsync(ct))!,"stale credential rejection must not change account/session/token rows");
    }
}
