using BuildingBlocks.Abstractions.Jobs;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Arquitectura.Tests.OrganizationJobs;

public sealed class PdfJobScopeBoundaryTests
{
    [Fact]
    public void ReportScopeExposesOnlyOpaqueReadModelScopeAndIsRegisteredOnlyWithReports()
    {
        var method=Assert.Single(typeof(IPdfReportJobScope).GetMethods());
        Assert.Equal("get_ScopeId",method.Name);
        Assert.Empty(method.GetParameters());
        using var root=new WebApplicationFactory<global::Program>();
        using var on=root.WithWebHostBuilder(builder=>
        {
            builder.UseEnvironment("Production");builder.UseSetting("Documents:Enabled","true");
            builder.UseSetting("Documents:Reports:Enabled","true");builder.UseSetting("Documents:Reports:License","Community");
            builder.UseSetting("Documents:Storage:RootDirectory",Path.Combine(Path.GetTempPath(),"scope-fixture-"+Guid.NewGuid().ToString("N")));
            builder.UseSetting("ConnectionStrings:DefaultConnection"," ");builder.UseSetting("ApiKey:Key",Guid.NewGuid().ToString("N"));
            builder.UseSetting("Jwt:Key",Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N"));
        });
        using(var scope=on.Services.CreateScope())
        {
            var readModelScope=scope.ServiceProvider.GetRequiredService<IPdfReportJobScope>();
            Assert.True(readModelScope.ScopeId.TryGetValue(out var id));Assert.NotEqual(Guid.Empty,id);
        }
        using var off=root.WithWebHostBuilder(builder=>
        {
            builder.UseEnvironment("Production");builder.UseSetting("Documents:Enabled","true");builder.UseSetting("Documents:Reports:Enabled","false");
            builder.UseSetting("ConnectionStrings:DefaultConnection"," ");builder.UseSetting("ApiKey:Key",Guid.NewGuid().ToString("N"));
            builder.UseSetting("Jwt:Key",Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N"));
        });
        using var disabled=off.Services.CreateScope();Assert.Null(disabled.ServiceProvider.GetService<IPdfReportJobScope>());
    }
}
