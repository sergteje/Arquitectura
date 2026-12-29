using FluentAssertions;
using Moq;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Infrastructure.Persistence;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Persistence;

public sealed class LabRequestRepositoryContractTests
{
    private const long Org = 9007199254740993L, Request = 9007199254741001L;
    private const string Detail = """
        {"organizationId":"9007199254740993","requestId":"9007199254741001","subject":"Fixture","notes":null,"state":"draft","version":"AABBCCDDEEFF0011","createdAtUtc":"2026-12-26T00:00:00Z","updatedAtUtc":"2026-12-26T00:00:00Z","lines":[{"lineNumber":1,"text":"First"}]}
        """;

    [Theory]
    [InlineData(1,"ORGANIZATION_NOT_FOUND")]
    [InlineData(2,"ORGANIZATION_FORBIDDEN")]
    [InlineData(3,"LAB_REQUEST_NOT_FOUND")]
    [InlineData(4,"LAB_REQUEST_INVALID")]
    [InlineData(6,"LAB_REQUEST_CONFLICT")]
    [InlineData(99,"DATABASE_ERROR")]
    public async Task MapsDatabaseRejectionsAsResults(int status,string code)
    {
        var token=TestContext.Current.CancellationToken;
        using var fixture=new LabRequestSqlFixture(status,null);
        var repository=new LabRequestRepository(fixture.ConnectionFactory,new RecordingLogger<LabRequestRepository>());
        (await repository.GetAsync(42,Org,Request,token)).ShouldFail().Code.Should().Be(code);
        fixture.AssertCommand("dbo.sp_LabRequest_Read",Org,42);
        fixture.Value("RequestId").Should().Be(Request);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("null")]
    [InlineData("not json")]
    [InlineData("{}")]
    public async Task MalformedSuccessCannotBecomeAFalseResult(string? payload)
    {
        var token=TestContext.Current.CancellationToken;
        using var fixture=new LabRequestSqlFixture(0,payload);
        var logger=new RecordingLogger<LabRequestRepository>();
        var repository=new LabRequestRepository(fixture.ConnectionFactory,logger);
        (await repository.GetAsync(42,Org,Request,token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        logger.Entries.Should().ContainSingle();
    }

    [Theory]
    [InlineData("""{"totalCount":0,"page":1,"pageSize":20}""")]
    [InlineData("""{"items":null,"totalCount":0,"page":1,"pageSize":20}""")]
    public async Task MissingOrNullListItemsIsProtocolFailureRatherThanFalseEmptySuccess(string payload)
    {
        var token=TestContext.Current.CancellationToken;
        using var fixture=new LabRequestSqlFixture(0,payload);
        var repository=new LabRequestRepository(fixture.ConnectionFactory,new RecordingLogger<LabRequestRepository>());
        (await repository.ListAsync(42,Org,1,20,token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
    }

    [Theory]
    [InlineData("9007199254740994","9007199254741001","AABBCCDDEEFF0011")]
    [InlineData("9007199254740993","9007199254741002","AABBCCDDEEFF0011")]
    [InlineData("9007199254740993","9007199254741001","not-hex")]
    public async Task UnexpectedScopeIdentityOrVersionCannotEscapeDatabaseProtocol(string organizationId,string requestId,string version)
    {
        var token=TestContext.Current.CancellationToken;
        var payload=Detail.Replace("9007199254740993",organizationId)
            .Replace("9007199254741001",requestId)
            .Replace("AABBCCDDEEFF0011",version);
        using var fixture=new LabRequestSqlFixture(0,payload);
        var repository=new LabRequestRepository(fixture.ConnectionFactory,new RecordingLogger<LabRequestRepository>());
        (await repository.GetAsync(42,Org,Request,token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
    }

    [Fact]
    public async Task ListCannotReturnAnUnexpectedOrganization()
    {
        var token=TestContext.Current.CancellationToken;
        using var fixture=new LabRequestSqlFixture(0,"""
            {"items":[{"organizationId":"9007199254740994","requestId":"9007199254741001","subject":"fixture","state":"draft","version":"AABBCCDDEEFF0011","createdAtUtc":"2026-12-26T00:00:00Z","updatedAtUtc":"2026-12-26T00:00:00Z"}],"totalCount":1,"page":1,"pageSize":20}
            """);
        var repository=new LabRequestRepository(fixture.ConnectionFactory,new RecordingLogger<LabRequestRepository>());
        (await repository.ListAsync(42,Org,1,20,token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
    }

    [Theory]
    [InlineData("0","1","LAB_REQUEST_INVALID")]
    [InlineData("9223372036854775807","9223372036854775807","SCALED_NUMBER_OVERFLOW")]
    public async Task InvalidPricingDoesNotOpenAConnection(string quantity,string price,string expectedError)
    {
        var token=TestContext.Current.CancellationToken;
        using var fixture=new LabRequestSqlFixture(0,Detail);
        var repository=new LabRequestRepository(fixture.ConnectionFactory,new RecordingLogger<LabRequestRepository>());
        var body=new SaveLabRequestBody("Fixture",null,["First"],"AABBCCDDEEFF0011",
            Pricing:new SaveLabRequestPricing("EUR",[new(quantity,price)]));
        (await repository.SaveAsync(42,Org,Request,Convert.FromHexString(body.Version!),body,token))
            .ShouldFail().Code.Should().Be(expectedError);
        Mock.Get(fixture.ConnectionFactory).Verify(factory=>factory.CreateConnection(),Times.Never());
    }

    [Theory]
    [InlineData("799","999",true)]
    [InlineData("799","1000",false)]
    [InlineData("800","1000",false)]
    public async Task ExactPricingProjectionCannotBeSubstitutedBySql(string returnedPrice,string returnedAmount,bool expectedSuccess)
    {
        var token=TestContext.Current.CancellationToken;
        var pricing=System.Text.Json.JsonSerializer.Serialize(new
        {
            currency="EUR",totalMinor=returnedAmount,
            lines=new[]{new {quantityMilli="1250",unitPriceMinor=returnedPrice,lineTotalMinor=returnedAmount}}
        });
        var json=Detail.TrimEnd();
        var payload=json[..^1]+",\"pricing\":"+pricing+"}";
        using var fixture=new LabRequestSqlFixture(0,payload);
        var repository=new LabRequestRepository(fixture.ConnectionFactory,new RecordingLogger<LabRequestRepository>());
        var body=new SaveLabRequestBody("Fixture",null,["First"],"AABBCCDDEEFF0011",
            Pricing:new SaveLabRequestPricing("EUR",[new("1250","799")]));
        var result=await repository.SaveAsync(42,Org,Request,Convert.FromHexString(body.Version!),body,token);
        fixture.AssertCommand("dbo.sp_LabRequest_Save",Org,42);
        fixture.Value("PricingJson").Should().Be("""{"currency":"EUR","totalMinor":"999","lines":[{"quantityMilli":"1250","unitPriceMinor":"799","lineTotalMinor":"999"}]}""");
        if(expectedSuccess)
            result.ShouldSucceed().Pricing!.TotalMinor.Should().Be("999");
        else
            result.ShouldFail().Code.Should().Be("DATABASE_ERROR");
    }

    [Fact]
    public async Task DapperPassesExplicitActorScopeCompositeIdentityAndExactVersionAndLinePayload()
    {
        var token=TestContext.Current.CancellationToken;
        using(var fixture=new LabRequestSqlFixture(0,Detail))
        {
            var repository=new LabRequestRepository(fixture.ConnectionFactory,new RecordingLogger<LabRequestRepository>());
            var dto=(await repository.GetAsync(42,Org,Request,token)).ShouldSucceed();
            dto.RequestId.Should().Be(Request.ToString());
            dto.OrganizationId.Should().Be(Org.ToString());
            dto.Lines.Single().Text.Should().Be("First");
            fixture.AssertCommand("dbo.sp_LabRequest_Read",Org,42);
            fixture.Value("RequestId").Should().Be(Request);
        }
        using(var fixture=new LabRequestSqlFixture(0,Detail))
        {
            var repository=new LabRequestRepository(fixture.ConnectionFactory,new RecordingLogger<LabRequestRepository>());
            var version=Convert.FromHexString("AABBCCDDEEFF0011");
            var dto=(await repository.SaveAsync(42,Org,Request,version,new("Fixture",null,["First","Second"],"AABBCCDDEEFF0011"),token)).ShouldSucceed();
            dto.Version.Should().Be("AABBCCDDEEFF0011");
            fixture.AssertCommand("dbo.sp_LabRequest_Save",Org,42);
            fixture.Value("RequestId").Should().Be(Request);
            fixture.Value("ExpectedVersion").Should().BeEquivalentTo(version);
            fixture.Value("LinesJson").Should().Be("""["First","Second"]""");
            fixture.Value("PricingJson").Should().Be(DBNull.Value);
        }
        using(var fixture=new LabRequestSqlFixture(0,"""{"items":[],"totalCount":0,"page":3,"pageSize":10}"""))
        {
            var repository=new LabRequestRepository(fixture.ConnectionFactory,new RecordingLogger<LabRequestRepository>());
            (await repository.ListAsync(42,Org,3,10,token)).ShouldSucceed().Items.Should().BeEmpty();
            fixture.AssertCommand("dbo.sp_LabRequest_Read",Org,42);
            fixture.Value("RequestId").Should().Be(DBNull.Value);
            fixture.Value("Page").Should().Be(3);
            fixture.Value("PageSize").Should().Be(10);
        }
    }

    [Fact]
    public async Task ListChecksPageEnvelopeAndEveryIdentityIncludingFullPage()
    {
        var token = TestContext.Current.CancellationToken;
        var item = new LabRequestSummaryDto(Org.ToString(), Request.ToString(), "Fixture", "draft",
            "AABBCCDDEEFF0011", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);
        var page = new LabRequestPage([item, item with { RequestId = (Request + 1).ToString() }], 4, 2, 2);
        var options = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        using (var fixture = new LabRequestSqlFixture(0, System.Text.Json.JsonSerializer.Serialize(page, options)))
        {
            var repository = new LabRequestRepository(fixture.ConnectionFactory, new RecordingLogger<LabRequestRepository>());
            (await repository.ListAsync(42, Org, 2, 2, token)).ShouldSucceed().Items.Should().HaveCount(2);
        }
        foreach (var malformed in new[] { page with { Page = 1 }, page with { PageSize = 3 }, page with { TotalCount = 1 },
            page with { Items = null! }, page with { Items = [item, item with { RequestId = (Request + 1).ToString() },
                item with { RequestId = (Request + 2).ToString() }] },
            page with { Items = [null!] }, page with { Items = [item with { RequestId = "0" }] },
            page with { Items = [item with { RequestId = "invalid" }] }, page with { Items = [item with { RequestId = "01" }] } })
        {
            using var fixture = new LabRequestSqlFixture(0, System.Text.Json.JsonSerializer.Serialize(malformed, options));
            var repository = new LabRequestRepository(fixture.ConnectionFactory, new RecordingLogger<LabRequestRepository>());
            (await repository.ListAsync(42, Org, 2, 2, token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        }
    }

    [Fact]
    public async Task DetailAcceptsFiftyLinesAndRejectsEmptyOrOversizedProjection()
    {
        var token = TestContext.Current.CancellationToken;
        var options = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        var detail = System.Text.Json.JsonSerializer.Deserialize<LabRequestDto>(Detail, options)!;
        var lines = Enumerable.Range(1, 50).Select(i => new LabRequestLineDto(i, "Fixture")).ToList();
        using (var fixture = new LabRequestSqlFixture(0, System.Text.Json.JsonSerializer.Serialize(detail with { Lines = lines }, options)))
        {
            var repository = new LabRequestRepository(fixture.ConnectionFactory, new RecordingLogger<LabRequestRepository>());
            (await repository.GetAsync(42, Org, Request, token)).ShouldSucceed().Lines.Should().HaveCount(50);
        }
        foreach (var invalid in new[] { detail with { Lines = [] }, detail with { Lines = [..lines, new(51, "Fixture")] } })
        {
            using var fixture = new LabRequestSqlFixture(0, System.Text.Json.JsonSerializer.Serialize(invalid, options));
            var repository = new LabRequestRepository(fixture.ConnectionFactory, new RecordingLogger<LabRequestRepository>());
            (await repository.GetAsync(42, Org, Request, token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        }
    }

}
