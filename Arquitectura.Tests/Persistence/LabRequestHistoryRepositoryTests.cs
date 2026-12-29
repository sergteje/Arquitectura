using FluentAssertions;
using Modules.LabRequests.Infrastructure.Persistence;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Persistence;

public sealed class LabRequestHistoryRepositoryTests
{
    private const string History="""
        {"items":[{"action":"created","previousState":null,"state":"draft","occurredAtUtc":"2026-12-26T01:00:00Z"}],
          "totalCount":1,"page":1,"pageSize":20}
        """;

    [Fact]
    public async Task SafeHistoryAndExplicitEmptyPageUseTheActualScopedProcedure()
    {
        var token=TestContext.Current.CancellationToken;
        using(var fixture=new LabRequestSqlFixture(0,History))
        {
            var repository=new LabRequestRepository(fixture.ConnectionFactory,new RecordingLogger<LabRequestRepository>());
            var page=(await repository.GetHistoryAsync(42,2,3,1,20,token)).ShouldSucceed();
            page.Items.Single().PreviousState.Should().BeNull();
            page.Items.Single().State.Should().Be("draft");
            fixture.AssertCommand("dbo.sp_LabRequest_History",2,42);
            fixture.Value("RequestId").Should().Be(3L);
            fixture.Value("PageSize").Should().Be(20);
        }
        using(var fixture=new LabRequestSqlFixture(0,"""{"items":[],"totalCount":1,"page":2,"pageSize":20}"""))
        {
            var repository=new LabRequestRepository(fixture.ConnectionFactory,new RecordingLogger<LabRequestRepository>());
            (await repository.GetHistoryAsync(42,2,3,2,20,token)).ShouldSucceed().Items.Should().BeEmpty();
        }
    }

    [Fact]
    public async Task MalformedHistoryShapeOrEventCannotEscapeTheRepository()
    {
        var token=TestContext.Current.CancellationToken;
        foreach(var payload in new[] { History.Replace("created","raw-private-event"),History.Replace("draft","wrong"),
            History.Replace("previousState\":null","previousState\":\"wrong\""),History.Replace("page\":1","page\":2"),
            History.Replace("totalCount\":1","totalCount\":0"),"""{"items":[null],"totalCount":1,"page":1,"pageSize":20}""",
            History.Replace("pageSize\":20","pageSize\":19") })
        {
            using var fixture=new LabRequestSqlFixture(0,payload);
            var repository=new LabRequestRepository(fixture.ConnectionFactory,new RecordingLogger<LabRequestRepository>());
            (await repository.GetHistoryAsync(42,2,3,1,20,token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        }
    }

    [Fact]
    public async Task HistoryAcceptsExactPageCapacityAndRejectsExcessRows()
    {
        var token = TestContext.Current.CancellationToken;
        const string item = """{"action":"created","previousState":null,"state":"draft","occurredAtUtc":"2026-12-26T01:00:00Z"}""";
        foreach (var count in new[] { 2, 3 })
        {
            var payload = "{\"items\":[" + string.Join(",", Enumerable.Repeat(item, count)) + "],\"totalCount\":3,\"page\":1,\"pageSize\":2}";
            using var fixture = new LabRequestSqlFixture(0, payload);
            var repository = new LabRequestRepository(fixture.ConnectionFactory, new RecordingLogger<LabRequestRepository>());
            var result = await repository.GetHistoryAsync(42, 2, 3, 1, 2, token);
            if (count == 2)
                result.ShouldSucceed().Items.Should().HaveCount(2);
            else
                result.ShouldFail().Code.Should().Be("DATABASE_ERROR");
        }
    }

}
