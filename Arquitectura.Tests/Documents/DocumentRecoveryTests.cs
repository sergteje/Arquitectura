using BuildingBlocks.Abstractions.Documents;
using BuildingBlocks.Abstractions.Errors;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Modules.Documents.Infrastructure.Jobs;
using Modules.Documents.Persistence;
using Moq;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Documents;

public sealed class DocumentRecoveryTests
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2040, 2, 29, 23, 59, 59, TimeSpan.Zero));

    [Fact]
    public async Task Recovery_DeletesOnlyClaimedAndConfirmedOrphanFiles()
    {
        var deleted = Guid.NewGuid();
        var tracked = Guid.NewGuid();
        var orphan = Guid.NewGuid();
        var token = TestContext.Current.CancellationToken;
        var repository = new Mock<IDocumentRepository>(MockBehavior.Strict);
        var files = new Mock<IPrivateDocumentFileStore>(MockBehavior.Strict);

        repository.Setup(x => x.ClaimCleanupAsync(token)).ReturnsAsync(Result<List<Guid>>.Success([deleted]));
        repository.Setup(x => x.ForgetAsync(deleted, token)).ReturnsAsync(Result<bool>.Success(true));
        repository.Setup(x => x.ExistsAsync(tracked, token)).ReturnsAsync(Result<bool>.Success(true));
        repository.Setup(x => x.ExistsAsync(orphan, token)).ReturnsAsync(Result<bool>.Success(false));
        files.Setup(x => x.Delete(deleted)).Returns(Result.Success());
        files.Setup(x => x.Delete(orphan)).Returns(Result.Success());
        files.Setup(x => x.FindAgedFiles(_clock.GetUtcNow().AddHours(-1), 100)).Returns(Result<List<Guid>>.Success([tracked, orphan]));

        await using var provider = new ServiceCollection()
            .AddSingleton(repository.Object).AddSingleton(files.Object).BuildServiceProvider();
        using var recovery = new DocumentRecoveryService(provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<DocumentRecoveryService>.Instance, _clock);

        Assert.True((await recovery.RecoverAsync(token)).IsSuccess);
        files.Verify(x => x.Delete(deleted), Times.Once);
        files.Verify(x => x.Delete(orphan), Times.Once);
        files.Verify(x => x.Delete(tracked), Times.Never);
        repository.Verify(x => x.ForgetAsync(deleted, token), Times.Once);
    }

    [Fact]
    public async Task Recovery_PhysicalDeleteFailureRemainsDurableForRetry()
    {
        var id = Guid.NewGuid();
        var token = TestContext.Current.CancellationToken;
        var repository = new Mock<IDocumentRepository>(MockBehavior.Strict);
        var files = new Mock<IPrivateDocumentFileStore>(MockBehavior.Strict);
        repository.Setup(x => x.ClaimCleanupAsync(token)).ReturnsAsync(Result<List<Guid>>.Success([id]));
        files.Setup(x => x.Delete(id)).Returns(Result.Failure(DocumentFileErrors.StorageFailed()));
        files.Setup(x => x.FindAgedFiles(_clock.GetUtcNow().AddHours(-1), 100)).Returns(Result<List<Guid>>.Success([]));

        await using var provider = new ServiceCollection()
            .AddSingleton(repository.Object).AddSingleton(files.Object).BuildServiceProvider();
        using var recovery = new DocumentRecoveryService(provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<DocumentRecoveryService>.Instance, _clock);
        var result = await recovery.RecoverAsync(token);
        Assert.True(result.TryGetError(out var error));
        Assert.Equal("DOCUMENT_STORAGE_FAILED", error.Code);
        repository.Verify(x => x.ForgetAsync(It.IsAny<Guid>(), token), Times.Never);
    }

    [Fact]
    public async Task Recovery_MetadataOutageNeverDeletesUnverifiedOrphan()
    {
        var orphan = Guid.NewGuid();
        var token = TestContext.Current.CancellationToken;
        var repository = new Mock<IDocumentRepository>(MockBehavior.Strict);
        var files = new Mock<IPrivateDocumentFileStore>(MockBehavior.Strict);
        repository.Setup(x => x.ClaimCleanupAsync(token)).ReturnsAsync(Result<List<Guid>>.Success([]));
        repository.Setup(x => x.ExistsAsync(orphan, token)).ReturnsAsync(Result<bool>.Failure(CommonErrors.DatabaseUnavailable()));
        files.Setup(x => x.FindAgedFiles(_clock.GetUtcNow().AddHours(-1), 100)).Returns(Result<List<Guid>>.Success([orphan]));

        await using var provider = new ServiceCollection()
            .AddSingleton(repository.Object).AddSingleton(files.Object).BuildServiceProvider();
        using var recovery = new DocumentRecoveryService(provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<DocumentRecoveryService>.Instance, _clock);

        var result = await recovery.RecoverAsync(token);
        Assert.True(result.TryGetError(out var error));
        Assert.Equal("DATABASE_UNAVAILABLE", error.Code);
        files.Verify(x => x.Delete(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task Recovery_ClaimFailureDoesNotTouchFiles()
    {
        var token = TestContext.Current.CancellationToken;
        var repository = new Mock<IDocumentRepository>(MockBehavior.Strict);
        var files = new Mock<IPrivateDocumentFileStore>(MockBehavior.Strict);
        repository.Setup(x => x.ClaimCleanupAsync(token)).ReturnsAsync(Result<List<Guid>>.Failure(CommonErrors.DatabaseUnavailable()));
        await using var provider = new ServiceCollection()
            .AddSingleton(repository.Object).AddSingleton(files.Object).BuildServiceProvider();
        using var recovery = new DocumentRecoveryService(provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<DocumentRecoveryService>.Instance, _clock);

        Assert.True((await recovery.RecoverAsync(token)).IsFailure);
        Assert.Empty(files.Invocations);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RecoveryCancellationBeforeClaimedOrOrphanWorkNeverDeletesStorage(bool orphanPhase)
    {
        var id = Guid.NewGuid();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var repository = new Mock<IDocumentRepository>(MockBehavior.Strict);
        var files = new Mock<IPrivateDocumentFileStore>(MockBehavior.Strict);
        repository.Setup(x => x.ClaimCleanupAsync(cts.Token)).ReturnsAsync(() =>
        {
            if (!orphanPhase) cts.Cancel();
            return Result<List<Guid>>.Success(orphanPhase ? [] : [id]);
        });
        if (orphanPhase)
            files.Setup(x => x.FindAgedFiles(_clock.GetUtcNow().AddHours(-1), 100)).Returns(() =>
            {
                cts.Cancel();
                return Result<List<Guid>>.Success([id]);
            });

        await using var provider = new ServiceCollection()
            .AddSingleton(repository.Object).AddSingleton(files.Object).BuildServiceProvider();
        using var recovery = new DocumentRecoveryService(provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<DocumentRecoveryService>.Instance, _clock);
        var cancellation = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => recovery.RecoverAsync(cts.Token));

        Assert.Equal(cts.Token, cancellation.CancellationToken);
        files.Verify(x => x.Delete(It.IsAny<Guid>()), Times.Never);
        repository.Verify(x => x.ExistsAsync(It.IsAny<Guid>(), cts.Token), Times.Never);
        repository.Verify(x => x.ForgetAsync(It.IsAny<Guid>(), cts.Token), Times.Never);
    }

    [Fact]
    public async Task RecoveryRetainsFirstFailureWhileContinuingIndependentCleanup()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var forgotten = Guid.NewGuid();
        var orphan = Guid.NewGuid();
        var token = TestContext.Current.CancellationToken;
        var repository = new Mock<IDocumentRepository>(MockBehavior.Strict);
        var files = new Mock<IPrivateDocumentFileStore>(MockBehavior.Strict);
        repository.Setup(x => x.ClaimCleanupAsync(token)).ReturnsAsync(Result<List<Guid>>.Success([first, second, forgotten]));
        files.Setup(x => x.Delete(first)).Returns(Result.Failure(DocumentFileErrors.Conflict()));
        files.Setup(x => x.Delete(second)).Returns(Result.Failure(DocumentFileErrors.StorageFailed()));
        files.Setup(x => x.Delete(forgotten)).Returns(Result.Success());
        repository.Setup(x => x.ForgetAsync(forgotten, token)).ReturnsAsync(Result<bool>.Failure(CommonErrors.DatabaseUnavailable()));
        files.Setup(x => x.FindAgedFiles(_clock.GetUtcNow().AddHours(-1), 100)).Returns(Result<List<Guid>>.Success([orphan]));
        repository.Setup(x => x.ExistsAsync(orphan, token)).ReturnsAsync(Result<bool>.Success(false));
        files.Setup(x => x.Delete(orphan)).Returns(Result.Failure(DocumentFileErrors.Invalid()));

        await using var provider = new ServiceCollection()
            .AddSingleton(repository.Object).AddSingleton(files.Object).BuildServiceProvider();
        using var recovery = new DocumentRecoveryService(provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<DocumentRecoveryService>.Instance, _clock);
        var result = await recovery.RecoverAsync(token);

        Assert.True(result.TryGetError(out var error));
        Assert.Equal("DOCUMENT_STORAGE_CONFLICT", error.Code);
        foreach (var id in new[] { first, second, forgotten, orphan })
            files.Verify(x => x.Delete(id), Times.Once);
        repository.Verify(x => x.ForgetAsync(forgotten, token), Times.Once);
        repository.Verify(x => x.ForgetAsync(first, token), Times.Never);
        repository.Verify(x => x.ForgetAsync(second, token), Times.Never);
    }

    [Fact]
    public async Task HostedRecoveryReportsFailedPassAndRetriesOnNextFakeTick()
    {
        var token = TestContext.Current.CancellationToken;
        var clock = new ObservedTimerTimeProvider();
        var logger = new DocumentDurabilityLogger<DocumentRecoveryService>();
        var retried = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var repository = new Mock<IDocumentRepository>(MockBehavior.Strict);
        var files = new Mock<IPrivateDocumentFileStore>(MockBehavior.Strict);
        repository.SetupSequence(x => x.ClaimCleanupAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<List<Guid>>.Failure(CommonErrors.DatabaseUnavailable()))
            .ReturnsAsync(Result<List<Guid>>.Success([]));
        files.Setup(x => x.FindAgedFiles(It.IsAny<DateTimeOffset>(), 100))
            .Callback(() => retried.TrySetResult()).Returns(Result<List<Guid>>.Success([]));

        await using var provider = new ServiceCollection()
            .AddSingleton(repository.Object).AddSingleton(files.Object).BuildServiceProvider();
        using var recovery = new DocumentRecoveryService(provider.GetRequiredService<IServiceScopeFactory>(), logger, clock);
        await recovery.StartAsync(token);
        try
        {
            var registration = await clock.TimerRegistration.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
            Assert.Equal(TimeSpan.FromMinutes(1), registration.Period);
            clock.Advance(TimeSpan.FromMinutes(1));
            var warning = await logger.Warning.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
            Assert.Equal("DATABASE_UNAVAILABLE", warning.Fields["ErrorCode"]);
            clock.Advance(TimeSpan.FromMinutes(1));
            await retried.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
        }
        finally
        {
            await recovery.StopAsync(token);
        }
        repository.Verify(x => x.ClaimCleanupAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
        files.Verify(x => x.Delete(It.IsAny<Guid>()), Times.Never);
        Assert.Single(logger.Entries);
    }
}
