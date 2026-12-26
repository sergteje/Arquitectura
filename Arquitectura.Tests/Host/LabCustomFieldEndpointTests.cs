using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Modules.Auth.Services;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Errors;
using Modules.LabRequests.Persistence;
using Moq;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Host;

public sealed class LabCustomFieldEndpointTests
{
    [Fact]
    public async Task SchemaRoutesUseAuthenticatedActorAndExactVersionAndScope()
    {
        const long org=9007199254740993L,field=9007199254741001L;
        const string version="AABBCCDDEEFF0011";
        var ct=TestContext.Current.CancellationToken;
        var repository=new Mock<ILabRequestRepository>(MockBehavior.Strict);
        var schema=new LabCustomFieldSchemaDto(version,[new(field.ToString(),"Fixture","text",false,true,[])]);
        var saved=new MutationLabCustomFieldDto(version,field.ToString());
        repository.Setup(x=>x.GetCustomFieldsAsync(42,org,false,It.IsAny<CancellationToken>())).ReturnsAsync(Result<LabCustomFieldSchemaDto>.Success(schema));
        repository.Setup(x=>x.GetCustomFieldsAsync(42,org,true,It.IsAny<CancellationToken>())).ReturnsAsync(Result<LabCustomFieldSchemaDto>.Failure(LabRequestErrors.Forbidden()));
        repository.Setup(x=>x.SaveCustomFieldAsync(42,org,null,It.Is<byte[]>(b=>b.SequenceEqual(Convert.FromHexString(version))),It.Is<SaveLabCustomFieldBody>(b=>b.Label=="Fixture"),It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<MutationLabCustomFieldDto>.Success(saved));
        repository.Setup(x=>x.SaveCustomFieldAsync(42,org,null,It.IsAny<byte[]>(),It.Is<SaveLabCustomFieldBody>(b=>b.Label=="Limit"),It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<MutationLabCustomFieldDto>.Failure(LabCustomFieldErrors.SchemaLimit()));
        repository.Setup(x=>x.SaveCustomFieldAsync(42,org,field,It.IsAny<byte[]>(),It.IsAny<SaveLabCustomFieldBody>(),It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<MutationLabCustomFieldDto>.Success(saved));

        using var root=new WebApplicationFactory<global::Program>();
        using var factory=root.WithWebHostBuilder(builder=>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ConnectionStrings:DefaultConnection"," ");
            builder.UseSetting("Jwt:Key",Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N"));
            builder.UseSetting("ApiKey:Key",Guid.NewGuid().ToString("N"));
            builder.ConfigureTestServices(services=>services.AddSingleton(repository.Object));
        });
        using var client=factory.CreateClient();
        var route=$"/api/organizations/{org}/lab-requests/custom-fields";
        using(var anonymous=await client.GetAsync(route,ct))
            anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var scope=factory.Services.CreateScope();
        var jwt=scope.ServiceProvider.GetRequiredService<IJwtTokenService>();
        client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",jwt.GenerateAccessToken(42,"fixture@example.invalid"));
        using(var active=await client.GetAsync(route,ct))
        {
            active.StatusCode.Should().Be(HttpStatusCode.OK);
            active.Headers.CacheControl!.NoStore.Should().BeTrue();
            (await active.Content.ReadFromJsonAsync<LabCustomFieldSchemaDto>(ct))!.Fields.Single().FieldId.Should().Be(field.ToString());
        }
        using(var admin=await client.GetAsync(route+"/admin",ct))
            admin.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var body=new SaveLabCustomFieldBody(version,"Fixture","text",false,true,[]);
        using(var created=await client.PostAsJsonAsync(route,body,ct))
        {
            created.StatusCode.Should().Be(HttpStatusCode.Created);
            created.Headers.Location!.ToString().Should().Be(route+"/"+field);
        }
        using(var limit=await client.PostAsJsonAsync(route,body with { Label="Limit" },ct))
            limit.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using(var updated=await client.PutAsJsonAsync(route+"/"+field,body,ct))
            updated.StatusCode.Should().Be(HttpStatusCode.OK);
        using(var invalid=await client.PutAsJsonAsync(route+"/0",body,ct))
            invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        repository.VerifyAll();
    }
}
