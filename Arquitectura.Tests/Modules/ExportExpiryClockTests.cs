using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.AspNetCore;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Modules.DataTable.Contracts;
using Modules.DataTable.Features.DataTable.Handlers;
using Modules.DataTable.Infrastructure.DependencyInjection;
using Modules.DataTable.Persistence;
using Modules.DataTable.Scoped;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;
using static Arquitectura.Tests.Modules.ExportExpiryClockTests;

namespace Arquitectura.Tests.Modules;

public sealed class ExportExpiryClockTests
{
    internal static readonly DateTimeOffset Start = new DateTimeOffset(2040, 2, 29, 23, 59, 59, TimeSpan.Zero).AddTicks(123);
    internal const string GlobalPath = "/tmp/fixture.csv";
    internal const string GlobalFileName = "fixture.csv";
    internal const int Actor = 12;
    private const long Organization = 101;

    internal static FakeTimeProvider Clock()
    {
        var clock = new FakeTimeProvider(Start);
        clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("Fixture+14", TimeSpan.FromHours(14), "Fixture+14", "Fixture+14"));
        return clock;
    }

    internal static ExportRequestRecord Completed(Guid id, bool isScoped, DateTime? expiry) => new(
        RequestId: id, TableKey: isScoped ? "LabRequests" : "WeatherForecasts", Status: "Completed",
        FiltersJson: "[]", Search: null, SortingJson: "[]", Page: 1, PageSize: 1, AllFiltered: true,
        SortColumn: null, SortDirection: null, FileName: isScoped ? $"LabRequests-{id:N}.csv" : GlobalFileName,
        FilePath: isScoped ? null : GlobalPath, ErrorMessage: null,
        CreatedAt: Start.UtcDateTime.AddMinutes(-1), CompletedAt: Start.UtcDateTime, ExpiresAt: expiry,
        Format: "csv", OrganizationId: isScoped ? Organization : null, AccessMask: isScoped ? (byte)1 : (byte)0,
        ActorUserId: isScoped ? Actor : null);

    [Theory]
    [InlineData(false, -1L, false)]
    [InlineData(false, 0L, true)]
    [InlineData(false, 1L, true)]
    [InlineData(false, null, true)]
    [InlineData(true, -1L, false)]
    [InlineData(true, 0L, false)]
    [InlineData(true, 1L, true)]
    [InlineData(true, null, false)]
    public async Task StatusAndDownloadPreserveLegacyInclusiveAndScopedStrictExpiry(bool isScoped, long? ticks, bool ready)
    {
        var token = TestContext.Current.CancellationToken;
        var clock = Clock();
        var id = Guid.NewGuid();
        var demand = isScoped ? new OrganizationGridDemand(Organization, Actor) : null;
        var record = Completed(id, isScoped, ticks is { } offset ? Start.UtcDateTime.AddTicks(offset) : null);
        var global = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var scoped = new Mock<ILabRequestGridRepository>(MockBehavior.Strict);
        var storage = new Mock<IExportFileStorage>(MockBehavior.Strict);
        if (isScoped)
            scoped.Setup(x => x.GetExportAsync(Organization, Actor, id, token)).ReturnsAsync(Result<ExportRequestRecord>.Success(record));
        else
            global.Setup(x => x.GetExportRequestAsync(Actor, id, token)).ReturnsAsync(Result<ExportRequestRecord>.Success(record));
        await using var content = new MemoryStream("fixture"u8.ToArray());
        var file = new DataTableExportDownload(content, record.FileName!, "text/csv");
        if (ready)
        {
            if (isScoped)
                storage.Setup(x => x.OpenScopedReadAsync(record.FileName!, token)).ReturnsAsync(Result<DataTableExportDownload>.Success(file));
            else
                storage.Setup(x => x.OpenReadAsync(GlobalPath, GlobalFileName, token)).ReturnsAsync(Result<DataTableExportDownload>.Success(file));
        }

        var status = (await new GetDataTableExportStatusQueryHandler(global.Object, clock, scoped.Object)
            .Handle(new(id, Actor) { OrganizationScope = demand }, token)).ShouldSucceed();
        status.Status.Should().Be("Completed");
        status.FileName.Should().Be(record.FileName);
        var url = isScoped ? $"/api/organizations/{Organization}/datatable/exports/{id}/download" : $"/api/datatable/exports/{id}/download";
        status.DownloadUrl.Should().Be(ready ? url : null);

        var download = await new GetDataTableExportDownloadQueryHandler(global.Object, storage.Object, clock, scoped.Object)
            .Handle(new(id, Actor) { OrganizationScope = demand }, token);
        if (ready)
        {
            download.ShouldSucceed().Should().BeSameAs(file);
            if (isScoped) storage.Verify(x => x.OpenScopedReadAsync(record.FileName!, token), Times.Once);
            else storage.Verify(x => x.OpenReadAsync(GlobalPath, GlobalFileName, token), Times.Once);
        }
        else
        {
            var error = download.ShouldFail().Error;
            error.Code.Should().Be("EXPORT_NOT_FOUND");
            ResultStatus.Map(error).Should().Be(404);
        }

        if (isScoped) scoped.Verify(x => x.GetExportAsync(Organization, Actor, id, token), Times.Exactly(2));
        else global.Verify(x => x.GetExportRequestAsync(Actor, id, token), Times.Exactly(2));
        global.VerifyNoOtherCalls();
        scoped.VerifyNoOtherCalls();
        storage.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ExpiryIsEvaluatedAfterTheAsynchronousScopedOrLegacyLookup(bool isScoped, bool download)
    {
        var token = TestContext.Current.CancellationToken;
        var clock = Clock();
        var id = Guid.NewGuid();
        var demand = isScoped ? new OrganizationGridDemand(Organization, Actor) : null;
        var record = Completed(id, isScoped, Start.UtcDateTime.AddTicks(1));
        var global = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var scoped = new Mock<ILabRequestGridRepository>(MockBehavior.Strict);
        var storage = new Mock<IExportFileStorage>(MockBehavior.Strict);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<Result<ExportRequestRecord>>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<Result<ExportRequestRecord>> Lookup()
        {
            entered.TrySetResult();
            return release.Task;
        }
        if (isScoped)
            scoped.Setup(x => x.GetExportAsync(Organization, Actor, id, token)).Returns(Lookup);
        else
            global.Setup(x => x.GetExportRequestAsync(Actor, id, token)).Returns(Lookup);

        if (download)
        {
            var pending = new GetDataTableExportDownloadQueryHandler(global.Object, storage.Object, clock, scoped.Object)
                .Handle(new(id, Actor) { OrganizationScope = demand }, token).AsTask();
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
            pending.IsCompleted.Should().BeFalse();
            clock.Advance(TimeSpan.FromTicks(2));
            release.SetResult(Result<ExportRequestRecord>.Success(record));
            var error = (await pending.WaitAsync(TimeSpan.FromSeconds(5), token)).ShouldFail().Error;
            error.Code.Should().Be("EXPORT_NOT_FOUND");
            ResultStatus.Map(error).Should().Be(404);
        }
        else
        {
            var pending = new GetDataTableExportStatusQueryHandler(global.Object, clock, scoped.Object)
                .Handle(new(id, Actor) { OrganizationScope = demand }, token).AsTask();
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
            pending.IsCompleted.Should().BeFalse();
            clock.Advance(TimeSpan.FromTicks(2));
            release.SetResult(Result<ExportRequestRecord>.Success(record));
            (await pending.WaitAsync(TimeSpan.FromSeconds(5), token)).ShouldSucceed().DownloadUrl.Should().BeNull();
        }

        if (isScoped) scoped.Verify(x => x.GetExportAsync(Organization, Actor, id, token), Times.Once);
        else global.Verify(x => x.GetExportRequestAsync(Actor, id, token), Times.Once);
        global.VerifyNoOtherCalls();
        scoped.VerifyNoOtherCalls();
        storage.VerifyNoOtherCalls();
    }

}

// Keep the generated host/DI integration test outside the pure mutation selector.
public sealed class ExportExpiryClockGeneratedDispatchTests
{
    [Fact]
    public async Task GeneratedMediatorResolvesTheOverriddenClockAndKeepsTheLegacyEqualityBoundary()
    {
        var token = TestContext.Current.CancellationToken;
        using var defaults = new ServiceCollection().AddDataTableModule(new ConfigurationBuilder().Build()).BuildServiceProvider();
        defaults.GetServices<TimeProvider>().Should().ContainSingle().Which.Should().BeSameAs(TimeProvider.System);

        var clock = Clock();
        var id = Guid.NewGuid();
        var global = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var storage = new Mock<IExportFileStorage>(MockBehavior.Strict);
        global.Setup(x => x.GetExportRequestAsync(Actor, id, token))
            .ReturnsAsync(Result<ExportRequestRecord>.Success(Completed(id, false, Start.UtcDateTime)));
        await using var content = new MemoryStream("fixture"u8.ToArray());
        var file = new DataTableExportDownload(content, GlobalFileName, "text/csv");
        storage.Setup(x => x.OpenReadAsync(GlobalPath, GlobalFileName, token)).ReturnsAsync(Result<DataTableExportDownload>.Success(file));

        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Documents:Enabled", "false");
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("Jwt:Key", Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)));
            builder.UseSetting("ApiKey:Key", Guid.NewGuid().ToString("N"));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
                services.RemoveAll<IDataTableRepository>();
                services.AddSingleton(global.Object);
                services.RemoveAll<IExportFileStorage>();
                services.AddSingleton(storage.Object);
            });
        });

        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetServices<TimeProvider>().Should().ContainSingle().Which.Should().BeSameAs(clock);
        var mediator = scope.ServiceProvider.GetRequiredService<ResulTus.Mediator.IMediator>();
        (await mediator.Send<GetDataTableExportStatusQuery, Result<DataTableExportStatusDto, RequestError>>(new(id, Actor), token))
            .ShouldSucceed().DownloadUrl.Should().Be($"/api/datatable/exports/{id}/download");
        (await mediator.Send<GetDataTableExportDownloadQuery, Result<DataTableExportDownload, RequestError>>(new(id, Actor), token))
            .ShouldSucceed().Should().BeSameAs(file);

        clock.Advance(TimeSpan.FromTicks(1));
        (await mediator.Send<GetDataTableExportStatusQuery, Result<DataTableExportStatusDto, RequestError>>(new(id, Actor), token))
            .ShouldSucceed().DownloadUrl.Should().BeNull();
        (await mediator.Send<GetDataTableExportDownloadQuery, Result<DataTableExportDownload, RequestError>>(new(id, Actor), token))
            .ShouldFail().Error.Code.Should().Be("EXPORT_NOT_FOUND");

        global.Verify(x => x.GetExportRequestAsync(Actor, id, token), Times.Exactly(4));
        storage.Verify(x => x.OpenReadAsync(GlobalPath, GlobalFileName, token), Times.Once);
        global.VerifyNoOtherCalls();
        storage.VerifyNoOtherCalls();
    }
}
