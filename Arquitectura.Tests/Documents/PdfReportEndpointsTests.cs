using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Modules.Documents.Contracts;
using Modules.Documents.Errors;
using Moq;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Documents;

public sealed class PdfReportEndpointsTests
{
    [Fact]
    public async Task ReportRoutesExposeOnlyAuthenticatedScopedResultsAndRequireExplicitProductionOptIn()
    {
        var token = TestContext.Current.CancellationToken;
        var key = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
        var machineKey = Guid.NewGuid().ToString("N");
        var id = Guid.NewGuid();
        var dto = new PdfReportJobDto(id, "5", "0000000000000001", "en-US", "Pending", null, null,
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1));
        var service = new Mock<IPdfReportJobService>(MockBehavior.Strict);
        service.Setup(x => x.CreateAsync(1, 5, new CreatePdfReportBody("en-US"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<PdfReportJobDto>.Success(dto));
        service.Setup(x => x.CreateAsync(1, 5, new CreatePdfReportBody("xx"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<PdfReportJobDto>.Failure(PdfReportJobErrors.Invalid()));
        service.Setup(x => x.StatusAsync(1, id, It.IsAny<CancellationToken>())).ReturnsAsync(Result<PdfReportJobDto>.Success(dto));
        service.Setup(x => x.StatusAsync(2, id, It.IsAny<CancellationToken>())).ReturnsAsync(Result<PdfReportJobDto>.Failure(PdfReportJobErrors.NotAvailable()));
        service.Setup(x => x.CancelAsync(1, id, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Success());
        service.Setup(x => x.CancelAsync(2, id, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Failure(PdfReportJobErrors.Conflict()));
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Documents:Enabled", "true");
            builder.UseSetting("Documents:Reports:Enabled", "true");
            builder.UseSetting("Documents:Reports:License", "Community");
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("Jwt:Key", key);
            builder.UseSetting("ApiKey:Key", machineKey);
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IPdfReportJobService>();
                services.AddSingleton(service.Object);
            });
        });
        using var client = factory.CreateClient();
        var path = $"/api/documents/1/reports/{id}";
        using (var anonymous = await client.GetAsync(path, token))
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(key));
        using (var created = await client.PostAsJsonAsync("/api/documents/1/reports/5", new CreatePdfReportBody("en-US"), token))
        {
            Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
            Assert.Equal(path, created.Headers.Location?.OriginalString);
            Assert.Equal(dto, await created.Content.ReadFromJsonAsync<PdfReportJobDto>(token));
            Assert.True(created.Headers.CacheControl?.NoStore);
        }
        using (var invalid = await client.PostAsJsonAsync("/api/documents/1/reports/5", new CreatePdfReportBody("xx"), token))
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using (var status = await client.GetAsync(path, token))
            Assert.Equal(HttpStatusCode.OK, status.StatusCode);
        using (var status = await client.GetAsync($"/api/documents/2/reports/{id}", token))
            Assert.Equal(HttpStatusCode.NotFound, status.StatusCode);
        using (var cancel = await client.DeleteAsync(path, token))
            Assert.Equal(HttpStatusCode.NoContent, cancel.StatusCode);
        using (var conflict = await client.DeleteAsync($"/api/documents/2/reports/{id}", token))
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);

        using var disabled = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Documents:Enabled", "true");
            builder.UseSetting("Documents:Reports:Enabled", "true");
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("Jwt:Key", key);
            builder.UseSetting("ApiKey:Key", machineKey);
        });
        using var disabledClient = disabled.CreateClient();
        disabledClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(key));
        disabledClient.DefaultRequestHeaders.Add("X-API-Key", machineKey);
        using var missing = await disabledClient.GetAsync(path, token);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    private static string CreateToken(string key)
    {
        static string Encode(byte[] value) => Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var header = Encode("""{"alg":"HS256","typ":"JWT"}"""u8.ToArray());
        var expiration = DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds();
        var payload = Encode(Encoding.UTF8.GetBytes($"{{\"sub\":\"1\",\"email\":\"reports@example.invalid\",\"exp\":{expiration},\"iss\":\"Arquitectura\",\"aud\":\"ArquitecturaClients\"}}"));
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(key));
        return $"{header}.{payload}.{Encode(hmac.ComputeHash(Encoding.UTF8.GetBytes(header + "." + payload)))}";
    }
}
