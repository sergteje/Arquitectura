using BuildingBlocks.Abstractions.Documents;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Modules.DataTable.Infrastructure.DependencyInjection;
using Modules.DataTable.Infrastructure.Jobs;
using Modules.DataTable.Infrastructure.Persistence;
using Modules.DataTable.Jobs;
using Modules.DataTable.Persistence;
using Modules.Documents.Infrastructure.DependencyInjection;
using Modules.Documents.Infrastructure.Jobs;
using Modules.Documents.Persistence;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class RecoveryClockTests
{
    private static readonly DateTimeOffset Start = new(2040, 2, 29, 23, 59, 59, TimeSpan.Zero);

    private static ExportFileStorage Storage(string directory, TimeProvider clock) => new(
        Options.Create(new DataTableExportOptions { OutputDirectory = directory }),
        NullLogger<ExportFileStorage>.Instance, clock);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExportPublicationUsesNativeMtimeButRecoveryTouchesUseTheInjectedClock(bool scoped)
    {
        var token = TestContext.Current.CancellationToken;
        var clock = new FakeTimeProvider(Start);
        var directory = Path.Combine(Path.GetTempPath(), "export-clock-" + Guid.NewGuid().ToString("N"));
        var name = $"{(scoped ? "LabRequests" : "WeatherForecasts")}-{Guid.NewGuid():N}.csv";
        var storage = Storage(directory, clock);
        try
        {
            // The initial write's timestamp belongs to the actual operating system.
            var before = TimeProvider.System.GetUtcNow().UtcDateTime;
            string path;
            await using (var first = (await storage.OpenWriteAsync(name, token)).ShouldSucceed())
            {
                await first.Content.WriteAsync("first"u8.ToArray(), token);
                path = (await first.CompleteAsync(token)).ShouldSucceed();
            }
            var after = TimeProvider.System.GetUtcNow().UtcDateTime;
            File.GetLastWriteTimeUtc(path).Should().BeOnOrAfter(before.AddSeconds(-2)).And.BeOnOrBefore(after.AddSeconds(2));

            // A recovered immutable publication is deliberately touched to extend its file retention.
            File.SetLastWriteTimeUtc(path, Start.UtcDateTime.AddHours(-30));
            storage.FindPublished(name).Should().Be(path);
            File.GetLastWriteTimeUtc(path).Should().Be(Start.UtcDateTime);

            clock.Advance(TimeSpan.FromMinutes(17));
            await using (var duplicate = (await storage.OpenWriteAsync(name, token)).ShouldSucceed())
            {
                await duplicate.Content.WriteAsync("duplicate"u8.ToArray(), token);
                (await duplicate.CompleteAsync(token)).ShouldSucceed().Should().Be(path);
            }
            File.GetLastWriteTimeUtc(path).Should().Be(clock.GetUtcNow().UtcDateTime);
            (await File.ReadAllTextAsync(path, token)).Should().Be("first");
            Directory.GetFiles(Path.GetDirectoryName(path)!).Should().ContainSingle().Which.Should().Be(path);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExportRecoverySamplesAfterReservationAndKeepsExactRetentionBoundary(bool scoped)
    {
        var token = TestContext.Current.CancellationToken;
        var clock = new FakeTimeProvider(Start);
        var directory = Path.Combine(Path.GetTempPath(), "export-cutoff-" + Guid.NewGuid().ToString("N"));
        var output = scoped ? Path.Combine(directory, "scoped") : directory;
        var prefix = scoped ? "LabRequests" : "WeatherForecasts";
        Directory.CreateDirectory(directory);
        if (scoped)
        {
            if (OperatingSystem.IsWindows()) Directory.CreateDirectory(output);
            else Directory.CreateDirectory(output, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        try
        {
            var next = Start.UtcDateTime.AddSeconds(1);
            async Task<string> Fixture(bool partial, DateTime mtime)
            {
                var name = $"{prefix}-{Guid.NewGuid():N}.csv";
                if (partial) name += "." + Guid.NewGuid().ToString("N") + ".part";
                var path = Path.Combine(output, name);
                await File.WriteAllTextAsync(path, "fixture", token);
                File.SetLastWriteTimeUtc(path, mtime);
                return path;
            }

            var equalFull = await Fixture(false, next.AddHours(-25));
            var expiredFull = await Fixture(false, next.AddHours(-25).AddSeconds(-1));
            var equalPart = await Fixture(true, next.AddHours(-1));
            var expiredPart = await Fixture(true, next.AddHours(-1).AddSeconds(-1));
            var unrelated = Path.Combine(output, "unrelated.csv");
            await File.WriteAllTextAsync(unrelated, "keep", token);
            File.SetLastWriteTimeUtc(unrelated, next.AddHours(-26));

            var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
            repository.Setup(x => x.GetExportDispatchBatchAsync(token)).Callback(() => clock.Advance(TimeSpan.FromSeconds(1)))
                .ReturnsAsync(Result<List<ExportDispatch>>.Success([]));
            var queue = new Mock<IExportJobQueue>(MockBehavior.Strict);
            await using var provider = new ServiceCollection()
                .AddSingleton(repository.Object).AddSingleton(queue.Object).AddSingleton(Storage(directory, clock)).BuildServiceProvider();
            using var recovery = new ExportRecoveryService(provider.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<ExportRecoveryService>.Instance, clock);

            (await recovery.RecoverAsync(token)).ShouldSucceed();
            File.Exists(equalFull).Should().BeTrue();
            File.Exists(equalPart).Should().BeTrue();
            File.Exists(expiredFull).Should().BeFalse();
            File.Exists(expiredPart).Should().BeFalse();
            File.Exists(unrelated).Should().BeTrue();
            repository.Verify(x => x.GetExportDispatchBatchAsync(token), Times.Once);
            repository.VerifyNoOtherCalls();
            queue.VerifyNoOtherCalls();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task ExportRecoveryWaitsForOneMinuteOfInjectedTimeAndStopsWithoutFurtherClaims()
    {
        var token = TestContext.Current.CancellationToken;
        var clock = new ObservedTimerTimeProvider(Start);
        var directory = Path.Combine(Path.GetTempPath(), "export-worker-" + Guid.NewGuid().ToString("N"));
        var claimed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        repository.Setup(x => x.GetExportDispatchBatchAsync(It.IsAny<CancellationToken>()))
            .Callback(() => claimed.TrySetResult()).ReturnsAsync(Result<List<ExportDispatch>>.Success([]));
        var queue = new Mock<IExportJobQueue>(MockBehavior.Strict);
        await using var provider = new ServiceCollection()
            .AddSingleton(repository.Object).AddSingleton(queue.Object).AddSingleton(Storage(directory, clock)).BuildServiceProvider();
        using var recovery = new ExportRecoveryService(provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<ExportRecoveryService>.Instance, clock);

        await recovery.StartAsync(token);
        try
        {
            var registration = await clock.TimerRegistration.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
            registration.DueTime.Should().Be(TimeSpan.FromMinutes(1));
            registration.Period.Should().Be(TimeSpan.FromMinutes(1));
            clock.Advance(TimeSpan.FromMinutes(1) - TimeSpan.FromTicks(1));
            claimed.Task.IsCompleted.Should().BeFalse();
            clock.Advance(TimeSpan.FromTicks(1));
            await claimed.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
        }
        finally
        {
            await recovery.StopAsync(token);
        }

        recovery.ExecuteTask!.IsCompleted.Should().BeTrue();
        recovery.ExecuteTask.IsFaulted.Should().BeFalse();
        clock.Advance(TimeSpan.FromMinutes(2));
        repository.Verify(x => x.GetExportDispatchBatchAsync(It.IsAny<CancellationToken>()), Times.Once);
        repository.VerifyNoOtherCalls();
        queue.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task DocumentRecoveryWaitsForOneMinuteAndUsesThePostClaimOrphanCutoff()
    {
        var token = TestContext.Current.CancellationToken;
        var clock = new ObservedTimerTimeProvider(Start);
        var expectedCutoff = Start.AddMinutes(1).AddSeconds(1).AddHours(-1);
        var inspected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var repository = new Mock<IDocumentRepository>(MockBehavior.Strict);
        var files = new Mock<IPrivateDocumentFileStore>(MockBehavior.Strict);
        repository.Setup(x => x.ClaimCleanupAsync(It.IsAny<CancellationToken>()))
            .Callback(() => clock.Advance(TimeSpan.FromSeconds(1))).ReturnsAsync(Result<List<Guid>>.Success([]));
        files.Setup(x => x.FindAgedFiles(expectedCutoff, 100))
            .Callback(() => inspected.TrySetResult()).Returns(Result<List<Guid>>.Success([]));
        await using var provider = new ServiceCollection().AddSingleton(repository.Object).AddSingleton(files.Object).BuildServiceProvider();
        using var recovery = new DocumentRecoveryService(provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<DocumentRecoveryService>.Instance, clock);

        await recovery.StartAsync(token);
        try
        {
            var registration = await clock.TimerRegistration.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
            registration.DueTime.Should().Be(TimeSpan.FromMinutes(1));
            registration.Period.Should().Be(TimeSpan.FromMinutes(1));
            clock.Advance(TimeSpan.FromMinutes(1) - TimeSpan.FromTicks(1));
            inspected.Task.IsCompleted.Should().BeFalse();
            clock.Advance(TimeSpan.FromTicks(1));
            await inspected.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
        }
        finally
        {
            await recovery.StopAsync(token);
        }

        recovery.ExecuteTask!.IsCompleted.Should().BeTrue();
        recovery.ExecuteTask.IsFaulted.Should().BeFalse();
        clock.Advance(TimeSpan.FromMinutes(2));
        repository.Verify(x => x.ClaimCleanupAsync(It.IsAny<CancellationToken>()), Times.Once);
        files.Verify(x => x.FindAgedFiles(expectedCutoff, 100), Times.Once);
        repository.VerifyNoOtherCalls();
        files.VerifyNoOtherCalls();
    }

    [Fact]
    public void RecoveryModulesComposeOneDefaultClockAndPreserveASuppliedClock()
    {
        var config = new ConfigurationBuilder().Build();
        using var defaults = new ServiceCollection().AddDataTableModule(config).AddDocumentsModule(config).BuildServiceProvider();
        defaults.GetServices<TimeProvider>().Should().ContainSingle().Which.Should().BeSameAs(TimeProvider.System);

        var clock = new FakeTimeProvider(Start);
        using var overridden = new ServiceCollection().AddSingleton<TimeProvider>(clock)
            .AddDocumentsModule(config).AddDataTableModule(config).BuildServiceProvider();
        overridden.GetServices<TimeProvider>().Should().ContainSingle().Which.Should().BeSameAs(clock);
    }
}
