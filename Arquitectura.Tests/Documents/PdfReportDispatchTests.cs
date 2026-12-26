using System.Linq.Expressions;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Modules.Documents.Infrastructure.Jobs;
using Modules.Documents.Persistence;
using Moq;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Documents;

public sealed class PdfReportDispatchTests
{
    [Fact]
    public async Task DispatchOnlyOpaqueJobIdsAndKeepFailedEnqueuesDurable()
    {
        var token = TestContext.Current.CancellationToken;
        var id = Guid.NewGuid();
        var repository = new Mock<IPdfReportJobRepository>(MockBehavior.Strict);
        var queue = new Mock<IBackgroundJobQueue>(MockBehavior.Strict);
        repository.Setup(x => x.ClaimDispatchAsync(token)).ReturnsAsync(Result<List<Guid>>.Success([id]));
        queue.Setup(x => x.Enqueue(It.IsAny<Expression<Func<PdfReportJob, Task>>>()))
            .Callback<Expression<Func<PdfReportJob, Task>>>(expression =>
            {
                var call = Assert.IsAssignableFrom<MethodCallExpression>(expression.Body);
                Assert.Equal(nameof(PdfReportJob.ExecuteAsync), call.Method.Name);
                Assert.Equal(2, call.Arguments.Count); // opaque ID and Hangfire cancellation token only
                var capturedId = Expression.Lambda<Func<Guid>>(call.Arguments[0]).Compile()();
                Assert.Equal(id, capturedId);
            }).Returns("hangfire-fixture");

        await using var provider = new ServiceCollection().AddSingleton(repository.Object).AddSingleton(queue.Object).BuildServiceProvider();
        using var dispatch = new PdfReportDispatchService(provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<PdfReportDispatchService>.Instance);
        Assert.True((await dispatch.DispatchAsync(token)).IsSuccess);

        queue.Setup(x => x.Enqueue(It.IsAny<Expression<Func<PdfReportJob, Task>>>()))
            .Throws(new InvalidOperationException("Disposable queue outage"));
        var result = await dispatch.DispatchAsync(token);
        Assert.True(result.TryGetError(out var error));
        Assert.Equal("PDF_JOB_DISPATCH_FAILED", error.Code);

        repository.Setup(x => x.ClaimDispatchAsync(token)).ReturnsAsync(Result<List<Guid>>.Failure(CommonErrors.DatabaseUnavailable()));
        Assert.True((await dispatch.DispatchAsync(token)).IsFailure);
        queue.Verify(x => x.Enqueue(It.IsAny<Expression<Func<PdfReportJob, Task>>>()), Times.Exactly(2));
    }
}
