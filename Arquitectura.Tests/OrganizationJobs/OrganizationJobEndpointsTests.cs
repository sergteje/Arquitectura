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
using Modules.Organizations.Contracts;
using Modules.Organizations.Errors;
using Moq;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.OrganizationJobs;

public sealed class OrganizationJobEndpointsTests
{
    [Fact]
    public async Task ScopedJobRoutesRequireBearerNoStoreAndExplicitNonDevelopmentOptIn()
    {
        var token=TestContext.Current.CancellationToken;
        var key=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");var machine=Guid.NewGuid().ToString("N");var id=Guid.NewGuid();
        var dto=new OrganizationJobPage([new(id,"pdf-report","running","pdf",DateTimeOffset.UtcNow,DateTimeOffset.UtcNow.AddDays(1),false,true,false,null)],1,20,1);
        var panel=new Mock<IOrganizationJobPanel>(MockBehavior.Strict);
        panel.Setup(x=>x.ListAsync(1,1,20,It.IsAny<CancellationToken>())).ReturnsAsync(Result<OrganizationJobPage>.Success(dto));
        panel.Setup(x=>x.ListAsync(1,0,20,It.IsAny<CancellationToken>())).ReturnsAsync(Result<OrganizationJobPage>.Failure(OrganizationJobErrors.Invalid()));
        panel.Setup(x=>x.ListAsync(2,1,20,It.IsAny<CancellationToken>())).ReturnsAsync(Result<OrganizationJobPage>.Failure(OrganizationErrors.Forbidden()));
        panel.Setup(x=>x.CancelPdfAsync(1,id,It.IsAny<CancellationToken>())).ReturnsAsync(Result.Success());
        panel.Setup(x=>x.CancelPdfAsync(2,id,It.IsAny<CancellationToken>())).ReturnsAsync(Result.Failure(OrganizationJobErrors.Conflict()));
        using var root=new WebApplicationFactory<global::Program>();
        using var factory=root.WithWebHostBuilder(builder=>
        {
            builder.UseEnvironment("Production");builder.UseSetting("Jobs:OrganizationPanel:Enabled","true");builder.UseSetting("ConnectionStrings:DefaultConnection"," ");
            builder.UseSetting("Jwt:Key",key);builder.UseSetting("ApiKey:Key",machine);
            builder.ConfigureTestServices(services=>{services.RemoveAll<IOrganizationJobPanel>();services.AddSingleton(panel.Object);});
        });
        using var client=factory.CreateClient();
        using(var anonymous=await client.GetAsync("/api/organizations/1/jobs",token))Assert.Equal(HttpStatusCode.Unauthorized,anonymous.StatusCode);
        client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",Jwt(key));
        using(var list=await client.GetAsync("/api/organizations/1/jobs",token))
        {
            Assert.Equal(HttpStatusCode.OK,list.StatusCode);Assert.True(list.Headers.CacheControl?.NoStore);
            var actual=await list.Content.ReadFromJsonAsync<OrganizationJobPage>(token);Assert.NotNull(actual);Assert.Equal(id,Assert.Single(actual.Items).Id);
            Assert.False(Assert.Single(actual.Items).CanRetry);
        }
        using(var invalid=await client.GetAsync("/api/organizations/1/jobs?page=0",token))Assert.Equal(HttpStatusCode.BadRequest,invalid.StatusCode);
        using(var forbidden=await client.GetAsync("/api/organizations/2/jobs",token))Assert.Equal(HttpStatusCode.Forbidden,forbidden.StatusCode);
        using(var cancelled=await client.DeleteAsync($"/api/organizations/1/jobs/pdf-report/{id}",token))Assert.Equal(HttpStatusCode.NoContent,cancelled.StatusCode);
        using(var conflict=await client.DeleteAsync($"/api/organizations/2/jobs/pdf-report/{id}",token))Assert.Equal(HttpStatusCode.Conflict,conflict.StatusCode);
        using var disabled=root.WithWebHostBuilder(builder=>
        {
            builder.UseEnvironment("Production");builder.UseSetting("ConnectionStrings:DefaultConnection"," ");builder.UseSetting("Jwt:Key",key);builder.UseSetting("ApiKey:Key",machine);
        });
        using var disabledClient=disabled.CreateClient();disabledClient.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",Jwt(key));
        using var missing=await disabledClient.GetAsync("/api/organizations/1/jobs",token);Assert.Equal(HttpStatusCode.NotFound,missing.StatusCode);
    }
    private static string Jwt(string key)
    {
        static string Encode(byte[] value)=>Convert.ToBase64String(value).TrimEnd('=').Replace('+','-').Replace('/','_');
        var header=Encode("""{"alg":"HS256","typ":"JWT"}"""u8.ToArray());var expiration=DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds();
        var payload=Encode(Encoding.UTF8.GetBytes($"{{\"sub\":\"1\",\"email\":\"jobs@example.invalid\",\"exp\":{expiration},\"iss\":\"Arquitectura\",\"aud\":\"ArquitecturaClients\"}}"));
        using var hmac=new HMACSHA256(Encoding.UTF8.GetBytes(key));return $"{header}.{payload}.{Encode(hmac.ComputeHash(Encoding.UTF8.GetBytes(header+"."+payload)))}";
    }
}
