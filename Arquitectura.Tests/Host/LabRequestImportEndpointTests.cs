using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using BuildingBlocks.Abstractions.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Modules.LabRequests.Importing;
using Modules.LabRequests.Contracts;
using Moq;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Host;

public sealed class LabRequestImportEndpointTests
{
    [Fact]
    public async Task HttpPreviewAndCommitUseOnlySignedActorRouteScopeAndOpaquePreviewId()
    {
        var token = TestContext.Current.CancellationToken;
        const long organization = 9007199254740993L;
        var source = Guid.NewGuid();
        var invalid = Guid.NewGuid();
        var unknown = Guid.NewGuid();
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var good = new LabRequestImportSnapshot(new string('A', 64), [new(2, null, "Neutral", null, "Line", [])]);
        var bad = new LabRequestImportSnapshot(new string('B', 64), [new(2, null, null, null, "Line",
            [new("IMPORT_TEXT_REQUIRED", "subject", "error")])]);
        var preview = new LabRequestImportPreview(source, good.Sha256Hex, DateTimeOffset.UtcNow.AddHours(1), good.Rows, true, null, null);
        var invalidPreview = new LabRequestImportPreview(invalid, bad.Sha256Hex, DateTimeOffset.UtcNow.AddHours(1), bad.Rows, false, null, null);
        var receipt = new LabRequestImportReceipt(source, 1, DateTimeOffset.UtcNow);

        var access = new Mock<IOrganizationPermissionAccess>(MockBehavior.Strict);
        access.Setup(x => x.RequireAsync(organization, OrganizationPermissionCodes.ReadRequests, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<long>.Success(organization));
        access.Setup(x => x.RequireAsync(organization, OrganizationPermissionCodes.WriteRequests, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<long>.Success(organization));
        access.Setup(x => x.RequireAsync(organization, OrganizationPermissionCodes.ReadRequestNotes, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<long>.Success(organization));
        var reader = new Mock<ILabRequestImportReader>(MockBehavior.Strict);
        reader.Setup(x => x.ReadAsync(organization, source, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<LabRequestImportSnapshot>.Success(good));
        reader.Setup(x => x.ReadAsync(organization, invalid, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<LabRequestImportSnapshot>.Success(bad));
        var repository = new Mock<ILabRequestImportRepository>(MockBehavior.Strict);
        repository.Setup(x=>x.CheckEnabledAsync(42,organization,It.IsAny<CancellationToken>())).ReturnsAsync(Result<bool>.Success(true));
        repository.Setup(x => x.StorePreviewAsync(42, organization, source, good, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<LabRequestImportPreview>.Success(preview));
        repository.Setup(x => x.StorePreviewAsync(42, organization, invalid, bad, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<LabRequestImportPreview>.Success(invalidPreview));
        repository.Setup(x => x.CommitAsync(42, organization, source, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<LabRequestImportReceipt>.Success(receipt));
        repository.Setup(x => x.CommitAsync(42, organization, invalid, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<LabRequestImportReceipt>.Failure(LabRequestImportErrors.NotCommittable()));
        repository.Setup(x => x.CommitAsync(42, organization, unknown, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<LabRequestImportReceipt>.Failure(LabRequestImportErrors.NotAvailable()));

        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Documents:Enabled","true");
            builder.UseSetting("Documents:Storage:RootDirectory",Path.Combine(Path.GetTempPath(),"lab-import-mock-"+Guid.NewGuid().ToString("N")));
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("Jwt:Key", key);
            builder.UseSetting("ApiKey:Key", Guid.NewGuid().ToString("N"));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ILabRequestImportReader>();
                services.RemoveAll<ILabRequestImportRepository>();
                services.RemoveAll<IOrganizationPermissionAccess>();
                services.AddSingleton(access.Object);
                services.AddSingleton(reader.Object);
                services.AddSingleton(repository.Object);
            });
        });
        using var client = factory.CreateClient();
        var route = $"/api/organizations/{organization}/lab-requests/imports";
        using (var anonymous = await client.PostAsync($"{route}/{source}/preview", null, token))
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(key));
        using (var result = await client.PostAsJsonAsync($"{route}/{source}/preview?organizationId=99&actorUserId=99",
            new { documentId = unknown, organizationId = 99, actorUserId = 99 }, token))
        {
            Assert.Equal(HttpStatusCode.OK, result.StatusCode);
            Assert.True(result.Headers.CacheControl!.NoStore);
            var value = await result.Content.ReadFromJsonAsync<LabRequestImportPreview>(token);
            Assert.Equal(source, value!.PreviewId);
            Assert.True(value.CanCommit);
        }
        using (var result = await client.PostAsync($"{route}/{invalid}/preview", null, token))
        {
            Assert.Equal(HttpStatusCode.OK, result.StatusCode);
            var value = await result.Content.ReadFromJsonAsync<LabRequestImportPreview>(token);
            Assert.False(value!.CanCommit);
            Assert.Equal("IMPORT_TEXT_REQUIRED", Assert.Single(Assert.Single(value.Rows).Issues).Code);
        }
        using (var result = await client.PostAsJsonAsync($"{route}/{source}/commit",
            new { previewId = invalid, rows = new[] { new { subject = "Spoofed" } }, actorUserId = 99 }, token))
        {
            Assert.Equal(HttpStatusCode.OK, result.StatusCode);
            Assert.Equal(receipt, await result.Content.ReadFromJsonAsync<LabRequestImportReceipt>(token));
        }
        using (var denied = await client.PostAsync($"{route}/{invalid}/commit", null, token))
        {
            Assert.Equal(HttpStatusCode.Conflict, denied.StatusCode);
            Assert.Contains("LAB_IMPORT_NOT_COMMITTABLE", await denied.Content.ReadAsStringAsync(token), StringComparison.Ordinal);
        }
        using (var absent = await client.PostAsync($"{route}/{unknown}/commit", null, token))
            Assert.Equal(HttpStatusCode.NotFound, absent.StatusCode);
        using (var invalidId = await client.PostAsync($"{route}/{Guid.Empty}/preview", null, token))
            Assert.Equal(HttpStatusCode.BadRequest, invalidId.StatusCode);
        repository.VerifyAll();
        reader.VerifyAll();
        access.VerifyAll();
    }

    private static string CreateToken(string key)
    {
        static string B64(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var header = B64(Encoding.UTF8.GetBytes("{\"alg\":\"HS256\",\"typ\":\"JWT\"}"));
        var expiry = DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds();
        var payload = B64(Encoding.UTF8.GetBytes($"{{\"sub\":\"42\",\"exp\":{expiry},\"iss\":\"Arquitectura\",\"aud\":\"ArquitecturaClients\"}}"));
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(key));
        return $"{header}.{payload}.{B64(hmac.ComputeHash(Encoding.UTF8.GetBytes(header + "." + payload)))}";
    }
}
