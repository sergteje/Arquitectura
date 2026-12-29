using System.Linq.Expressions;
using Arquitectura.Tests.Persistence;
using BuildingBlocks.Abstractions.Jobs;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Modules.DataTable.Infrastructure.Jobs;
using Modules.DataTable.Infrastructure.Persistence;
using Modules.DataTable.Persistence;
using Moq;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class DataTableExportInfrastructureContractTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RepositoryExportFailures_ReturnModuleCodes()
    {
        var createRepository = new DataTableRepository(new ThrowingConnectionFactory(), new RecordingLogger<DataTableRepository>());
        var create = await createRepository.CreateExportRequestAsync(
            7,
            "WeatherForecasts",
            new ExportRequestPayload("[]", null, "[]", 1, 20, true, null, null),
            Token);
        create.ShouldFail().Code.Should().Be("EXPORT_ERROR");

        var getRepository = new DataTableRepository(new ThrowingConnectionFactory(), new RecordingLogger<DataTableRepository>());
        var get = await getRepository.GetExportRequestAsync(7, Guid.NewGuid(), Token);
        get.ShouldFail().Code.Should().Be("EXPORT_ERROR");

        var completeRepository = new DataTableRepository(new ThrowingConnectionFactory(), new RecordingLogger<DataTableRepository>());
        var complete = await completeRepository.CompleteExportRequestAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Completed",
            "file.csv",
            "file.csv",
            null,
            Token);
        complete.ShouldFail().Code.Should().Be("EXPORT_ERROR");
    }

    [Fact]
    public void BackgroundJobExportJobQueue_EnqueuesThroughSharedQueue()
    {
        var jobs = new Mock<IBackgroundJobQueue>();
        var captured = new List<Expression<Func<DataTableExportJob, Task>>>();
        jobs.Setup(x => x.Enqueue<DataTableExportJob>(It.IsAny<Expression<Func<DataTableExportJob, Task>>>()))
            .Callback<Expression<Func<DataTableExportJob, Task>>>(expression => captured.Add(expression))
            .Returns("job-1");
        var queue = new BackgroundJobExportJobQueue(
            jobs.Object,
            new RecordingLogger<BackgroundJobExportJobQueue>());
        var requestId = Guid.NewGuid();

        queue.Enqueue(requestId, 7);

        captured.Should().ContainSingle();
        var call = (MethodCallExpression)((LambdaExpression)captured[0]).Body;
        var args = call.Arguments.Select(argument => Expression.Lambda(argument).Compile().DynamicInvoke()).ToArray();
        args.Should().Equal(requestId, 7, CancellationToken.None);
    }

    [Fact]
    public void BackgroundJobExportJobQueue_WithoutScheduler_LogsWarningAndThrows()
    {
        var jobs = new Mock<IBackgroundJobQueue>();
        jobs.Setup(x => x.Enqueue<DataTableExportJob>(It.IsAny<Expression<Func<DataTableExportJob, Task>>>()))
            .Throws(new InvalidOperationException("Background job processing is not configured."));
        var logger = new RecordingLogger<BackgroundJobExportJobQueue>();
        var queue = new BackgroundJobExportJobQueue(jobs.Object, logger);

        var act = () => queue.Enqueue(Guid.NewGuid(), 7);

        act.Should().Throw<InvalidOperationException>();
        logger.Entries.Should().ContainSingle();
    }

    [Fact]
    public async Task RepositoryTechnicalFailures_PreserveOperationCodesAndDoNotLeakServerText()
    {
        var logger = new RecordingLogger<DataTableRepository>();
        var repository = new DataTableRepository(new ThrowingConnectionFactory(), logger);
        var id = Guid.NewGuid();
        var failures = new[]
        {
            ((await repository.GetUserViewByIdAsync(7, 5, Token)).ShouldFail(), "CONFIG_ERROR"),
            ((await repository.UpdateUserViewAsync(7, 5, "fixture", null, new(), false, Token)).ShouldFail(), "SAVE_CONFIG_ERROR"),
            ((await repository.SetDefaultUserViewAsync(7, 5, Token)).ShouldFail(), "RESET_CONFIG_ERROR"),
            ((await repository.DeleteUserPreferencesAsync(7, "WeatherForecasts", Token)).ShouldFail(), "RESET_CONFIG_ERROR"),
            ((await repository.ClaimExportRequestAsync(7, id, Guid.NewGuid(), Token)).ShouldFail(), "EXPORT_ERROR"),
            ((await repository.GetExportDispatchBatchAsync(Token)).ShouldFail(), "EXPORT_ERROR"),
        };
        foreach (var (error, code) in failures)
        {
            error.Code.Should().Be(code);
            error.Message.Should().NotContain("Salary");
        }
        logger.Entries.Should().HaveCount(failures.Length).And.OnlyContain(entry => entry.Level == LogLevel.Error
            && entry.Exception is InvalidOperationException);
    }
}
