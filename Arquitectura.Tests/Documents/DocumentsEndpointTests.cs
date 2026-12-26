using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using BuildingBlocks.Abstractions.Documents;
using BuildingBlocks.Abstractions.Errors;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Modules.Documents.Contracts;
using Moq;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Documents;

public sealed class DocumentsEndpointTests
{
    private static readonly string SigningKey = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task PrivateDocumentEndpointsRequireAuthenticationAndReturnNoStoreAttachments()
    {
        var id = Guid.NewGuid();
        var dto = new DocumentDto(id, "Informe.csv", DocumentFilePolicy.Csv, 3, DateTimeOffset.UtcNow.AddDays(1));
        var service = new Mock<IDocumentService>(MockBehavior.Strict);
        service.Setup(x => x.UploadAsync(1, "Informe.csv", DocumentFilePolicy.Csv, 3, It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .Returns(async (long _, string? _, string? _, long? _, Stream stream, CancellationToken token) =>
            {
                using var buffer = new MemoryStream();
                await stream.CopyToAsync(buffer, token);
                Assert.Equal("abc"u8.ToArray(), buffer.ToArray());
                return Result<DocumentDto>.Success(dto);
            });
        service.Setup(x => x.StatusAsync(1, id, It.IsAny<CancellationToken>())).ReturnsAsync(Result<DocumentDto>.Success(dto));
        service.Setup(x => x.OpenAsync(1, id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<AuthorizedDocumentContent>.Success(new(new MemoryStream("abc"u8.ToArray()), "Informe.csv", DocumentFilePolicy.Csv, 3, new string('0', 64), dto.ExpiresAt)));
        service.Setup(x => x.DeleteAsync(1, id, It.IsAny<CancellationToken>())).ReturnsAsync(Result<bool>.Success(true));
        service.Setup(x => x.StatusAsync(2, id, It.IsAny<CancellationToken>())).ReturnsAsync(Result<DocumentDto>.Failure(DocumentFileErrors.NotAvailable()));

        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Documents:Enabled", "true");
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("Jwt:Key", SigningKey);
            builder.UseSetting("ApiKey:Key", Guid.NewGuid().ToString("N"));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IDocumentService>();
                services.AddSingleton(service.Object);
            });
        });
        using var serviceScope = factory.Services.CreateScope();
        Assert.Same(service.Object, serviceScope.ServiceProvider.GetRequiredService<IAuthorizedDocumentReader>());
        using var client = factory.CreateClient();
        using (var anonymous = await client.GetAsync($"/api/documents/1/{id}", Token))
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken());
        using var body = new ByteArrayContent("abc"u8.ToArray());
        body.Headers.ContentType = new MediaTypeHeaderValue(DocumentFilePolicy.Csv);
        using var upload = await client.PostAsync("/api/documents/1?fileName=Informe.csv", body, Token);
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        Assert.Equal($"/api/documents/1/{id}", upload.Headers.Location?.OriginalString);
        Assert.True(upload.Headers.CacheControl?.NoStore);
        Assert.Equal(id, (await upload.Content.ReadFromJsonAsync<DocumentDto>(Token))!.Id);

        using var status = await client.GetAsync($"/api/documents/1/{id}", Token);
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);
        using var download = await client.GetAsync($"/api/documents/1/{id}/content", Token);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal(DocumentFilePolicy.Csv, download.Content.Headers.ContentType?.MediaType);
        Assert.True(download.Headers.CacheControl?.NoStore);
        Assert.Contains("nosniff", download.Headers.GetValues("X-Content-Type-Options"));
        Assert.Equal("abc", await download.Content.ReadAsStringAsync(Token));

        using var crossOrganization = await client.GetAsync($"/api/documents/2/{id}", Token);
        Assert.Equal(HttpStatusCode.NotFound, crossOrganization.StatusCode);
        using var deleted = await client.DeleteAsync($"/api/documents/1/{id}", Token);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
    }

    [Fact]
    public async Task DocumentsRoutesAreDisabledByDefaultInProduction()
    {
        using var root = new WebApplicationFactory<global::Program>();
        var machineKey = Guid.NewGuid().ToString("N");
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("Jwt:Key", SigningKey);
            builder.UseSetting("ApiKey:Key", machineKey);
        });
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-API-Key", machineKey);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken());
        using var response = await client.GetAsync($"/api/documents/1/{Guid.NewGuid()}", Token);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static string CreateToken()
    {
        static string Encode(byte[] value) => Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var header = Encode("""{"alg":"HS256","typ":"JWT"}"""u8.ToArray());
        var expiration = DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds();
        var payload = Encode(Encoding.UTF8.GetBytes($"{{\"sub\":\"1\",\"email\":\"docs@example.invalid\",\"exp\":{expiration},\"iss\":\"Arquitectura\",\"aud\":\"ArquitecturaClients\"}}"));
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(SigningKey));
        return $"{header}.{payload}.{Encode(hmac.ComputeHash(Encoding.UTF8.GetBytes(header + "." + payload)))}";
    }
}
