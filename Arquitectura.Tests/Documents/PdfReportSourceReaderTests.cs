using Modules.LabRequests.Contracts;
using Modules.LabRequests.Infrastructure.Persistence;
using Modules.LabRequests.Persistence;
using Modules.LabRequests.Errors;
using Moq;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Documents;

public sealed class PdfReportSourceReaderTests
{
    [Fact]
    public async Task SourceProjectionOrdersLinesAndDoesNotExposeNotes()
    {
        var token = TestContext.Current.CancellationToken;
        var source = new LabRequestDto("2", "3", "Fixture", "NEVER_INCLUDE_PRIVATE_NOTES", "draft", "0000000000000001",
            new DateTimeOffset(2026, 12, 26, 1, 0, 0, TimeSpan.FromHours(2)), DateTimeOffset.UtcNow,
            [new(2,"Second"),new(1,"First")]);
        var repository = new Mock<ILabRequestRepository>(MockBehavior.Strict);
        repository.Setup(x=>x.GetAsync(1,2,3,token)).ReturnsAsync(Result<LabRequestDto>.Success(source));
        var reader = new LabRequestReportReader(repository.Object);
        var snapshot = await reader.ReadAsync(1,2,3,token);
        Assert.True(snapshot.TryGetValue(out var value));
        Assert.NotNull(value);
        Assert.Equal("Fixture", value.Subject);
        Assert.Equal(new DateOnly(2026,12,25), value.CreatedDate);
        Assert.Equal(source.Version,value.Version);
        Assert.Equal(new[]{"First","Second"},value.Lines);
        Assert.DoesNotContain("NEVER_INCLUDE_PRIVATE_NOTES",System.Text.Json.JsonSerializer.Serialize(value));
        Assert.Null(value.GetType().GetProperty("Notes"));
    }

    [Fact]
    public async Task SourceAuthorizationFailureRemainsAResult()
    {
        var token=TestContext.Current.CancellationToken;
        var repository=new Mock<ILabRequestRepository>(MockBehavior.Strict);
        var error=LabRequestErrors.NotFound();
        repository.Setup(x=>x.GetAsync(1,2,3,token)).ReturnsAsync(Result<LabRequestDto>.Failure(error));
        var result=await new LabRequestReportReader(repository.Object).ReadAsync(1,2,3,token);
        Assert.True(result.TryGetError(out var actual));
        Assert.Equal(error,actual);
    }
}
