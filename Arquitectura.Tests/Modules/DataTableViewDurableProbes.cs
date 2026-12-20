using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BuildingBlocks.AspNetCore;
using FluentAssertions;
using FluentValidation.TestHelper;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Moq;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Features.DataTable.Handlers;
using Modules.DataTable.Features.DataTable.Validators;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

/// <summary>T6 verifier probes for S8/S16/S17/S18: views contract, ownership, sharing rejection and config rules.</summary>
public class DataTableViewDurableProbes : IClassFixture<DataTableViewDurableProbes.Factory>
{
    private const string TestJwtKey = "data-table-views-durable-probe-signing-key-0123456789";
    private readonly HttpClient _client;
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public sealed class Factory : WebApplicationFactory<global::Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("ASPNETCORE_ENVIRONMENT", "Development");
            builder.UseSetting("Jwt:Key", TestJwtKey);
        }
    }

    public DataTableViewDurableProbes(Factory factory) => _client = factory.CreateClient();

    private static string Jwt(int sub = 101)
    {
        static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var header = B64(Encoding.UTF8.GetBytes("{\"alg\":\"HS256\",\"typ\":\"JWT\"}"));
        var payload = B64(Encoding.UTF8.GetBytes($"{{\"sub\":\"{sub}\",\"email\":\"p{sub}@example.com\",\"exp\":{DateTimeOffset.UtcNow.AddMinutes(30).ToUnixTimeSeconds()},\"iss\":\"Arquitectura\",\"aud\":\"ArquitecturaClients\"}}"));
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(TestJwtKey));
        return $"{header}.{payload}.{B64(hmac.ComputeHash(Encoding.UTF8.GetBytes(header + "." + payload)))}";
    }

    private HttpRequestMessage Req(HttpMethod method, string path, string? json = null, bool auth = true)
    {
        var r = new HttpRequestMessage(method, path);
        if (auth) r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Jwt());
        if (json is not null) r.Content = new StringContent(json, Encoding.UTF8, "application/json");
        return r;
    }

    private const string Body = "{\"name\":\"View A\",\"configuration\":{\"schemaVersion\":1,\"density\":\"compact\",\"pageSize\":25}}";
    private static readonly (string Method, string Path, string? Json)[] Routes =
    [
        ("GET", "/api/datatable/{0}/views", null),
        ("GET", "/api/datatable/{0}/views/1", null),
        ("POST", "/api/datatable/{0}/views", Body),
        ("PUT", "/api/datatable/{0}/views/1", Body),
        ("DELETE", "/api/datatable/{0}/views/1", null),
        ("PUT", "/api/datatable/{0}/views/1/default", null)
    ];

    [Fact]
    public async Task ViewsRoutes_RequireAuth_AndExposureGuard()
    {
        foreach (var route in Routes)
        {
            var path = string.Format(route.Path, "WeatherForecasts");
            var unauth = new HttpRequestMessage(new HttpMethod(route.Method), path);
            if (route.Method is "POST" or "PUT" && !path.EndsWith("/default", StringComparison.Ordinal))
                unauth.Content = new StringContent(Body, Encoding.UTF8, "application/json");
            (await _client.SendAsync(unauth, Token)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, $"{route.Method} {path}");

            var denied = await _client.SendAsync(
                Req(new HttpMethod(route.Method), string.Format(route.Path, "Users"), route.Json), Token);
            var text = await denied.Content.ReadAsStringAsync(Token);
            denied.StatusCode.Should().Be(HttpStatusCode.NotFound, $"{route.Method} {path}: {text}");
            text.Should().Contain("TABLE_NOT_FOUND");
        }
    }

    public static IEnumerable<object[]> InvalidShapes()
    {
        yield return ["{\"name\":\"\",\"configuration\":{\"schemaVersion\":1}}"];
        yield return ["{\"name\":\"   \",\"configuration\":{\"schemaVersion\":1}}"];
        yield return ["{\"name\":\"" + new string('n', 101) + "\",\"configuration\":{\"schemaVersion\":1}}"];
        yield return ["{\"name\":\"v\",\"description\":\"" + new string('d', 501) + "\",\"configuration\":{\"schemaVersion\":1}}"];
        yield return ["{\"name\":\"v\"}"];
        yield return ["{\"name\":\"v\",\"configuration\":null}"];
        yield return ["{\"name\":\"v\",\"configuration\":{\"schemaVersion\":2}}"];
        yield return ["{\"name\":\"v\",\"configuration\":{\"schemaVersion\":1,\"pageSize\":0}}"];
        yield return ["{\"name\":\"v\",\"configuration\":{\"schemaVersion\":1,\"filters\":[null]}}"];
        yield return ["{\"name\":\"v\",\"configuration\":{\"schemaVersion\":1,\"sorting\":[null]}}"];
        yield return ["{\"name\":\"v\",\"configuration\":{\"schemaVersion\":1,\"columns\":[null]}}"];
        yield return ["{\"name\":\"v\",\"configuration\":{\"schemaVersion\":1,\"columns\":[{\"key\":\"\",\"order\":1}]}}"];
        yield return ["{\"name\":\"v\",\"configuration\":{\"schemaVersion\":1,\"columns\":[{\"key\":\"Date\",\"order\":-1}]}}"];
        yield return ["{\"name\":\"v\",\"configuration\":{\"schemaVersion\":1,\"columns\":[{\"key\":\"Date\",\"order\":1,\"width\":0}]}}"];
        yield return ["{\"name\":\"v\",\"configuration\":{\"schemaVersion\":1,\"filters\":[{\"id\":\"Summary\",\"operator\":\"\"}]}}"];
        yield return ["{\"name\":\"v\",\"configuration\":{\"schemaVersion\":1,\"sorting\":[{\"id\":\"\"}]}}"];
    }

    [Theory]
    [MemberData(nameof(InvalidShapes))]
    public async Task PostAndPut_InvalidShape_Return400ProblemDetailsWithErrors(string json)
    {
        foreach (var path in new[] { "/api/datatable/WeatherForecasts/views", "/api/datatable/WeatherForecasts/views/1" })
        {
            var method = path.EndsWith("/views", StringComparison.Ordinal) ? HttpMethod.Post : HttpMethod.Put;
            var response = await _client.SendAsync(Req(method, path, json), Token);
            var text = await response.Content.ReadAsStringAsync(Token);
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest, $"{method} {json}: {text}");
            response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
            text.Should().Contain("\"errors\"").And.Contain("\"status\":400");
            text.Should().NotContain("Exception");
        }
    }

    [Fact]
    public async Task MalformedJson_AndNonPositiveIds_Return400_AndNonIntegerId404()
    {
        (await _client.SendAsync(Req(HttpMethod.Post, "/api/datatable/WeatherForecasts/views", "{not json"), Token))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        foreach (var (method, path) in new[]
                 {
                     ("GET", "/api/datatable/WeatherForecasts/views/0"),
                     ("GET", "/api/datatable/WeatherForecasts/views/-1"),
                     ("PUT", "/api/datatable/WeatherForecasts/views/0"),
                     ("DELETE", "/api/datatable/WeatherForecasts/views/0"),
                     ("DELETE", "/api/datatable/WeatherForecasts/views/-1"),
                     ("PUT", "/api/datatable/WeatherForecasts/views/0/default"),
                     ("PUT", "/api/datatable/WeatherForecasts/views/-1/default")
                 })
        {
            var json = method == "PUT" && !path.EndsWith("/default", StringComparison.Ordinal) ? Body : null;
            var response = await _client.SendAsync(Req(new HttpMethod(method), path, json), Token);
            var text = await response.Content.ReadAsStringAsync(Token);
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest, $"{method} {path}: {text}");
            text.Should().Contain("\"errors\"").And.NotContain("CONFIG_ERROR");
        }

        (await _client.SendAsync(Req(HttpMethod.Get, "/api/datatable/WeatherForecasts/views/abc"), Token))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task SharedTrue_IsRejected400_OnPostAndPut()
    {
        const string shared = "{\"name\":\"View A\",\"configuration\":{\"schemaVersion\":1},\"isShared\":true}";
        foreach (var (method, path) in new[]
                 {
                     (HttpMethod.Post, "/api/datatable/WeatherForecasts/views"),
                     (HttpMethod.Put, "/api/datatable/WeatherForecasts/views/1")
                 })
        {
            var response = await _client.SendAsync(Req(method, path, shared), Token);
            var text = await response.Content.ReadAsStringAsync(Token);
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest, text);
            response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
            text.Should().Contain("VIEW_SHARING_NOT_SUPPORTED");
        }
    }

    private static JsonElement J(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static DataTableDefinitionDto Definition(bool globalSearch = true) =>
        new(
            "WeatherForecasts", "Pronosticos", null, 1, 20, 100, "comfortable",
            new DataTableCapabilitiesDto(globalSearch, true, true, true, true, true, false),
            [
                Col("Id", "integer", 60, 120), Col("Date", "date", 100, 200),
                Col("TemperatureC", "number", null, null), Col("Summary", "string", 140, 400),
                Col("Fixed", "string", null, null, sortable: false, filterable: false)
            ]);

    private static DataTableColumnDefinitionDto Col(
        string key, string type, int? min, int? max, bool sortable = true, bool filterable = true) =>
        new(key, key, null, type, null, null, true, 1, null, min, max, null, sortable, filterable, false,
            true, true, true, false, null,
            type switch { "string" => ["equals", "contains", "isEmpty"], "date" => ["equals", "before", "after", "between", "isToday"], _ => ["equals", "between", "greaterThan"] },
            null, null);

    private static DataTableViewDto View(string tableKey = "WeatherForecasts") =>
        new(5, tableKey, "View A", "d", new DataTableViewConfigurationDto(), false, false,
            DateTime.UnixEpoch, DateTime.UnixEpoch);

    private static (Mock<IDataTableRepository> Repo, Mock<IGridDataProviderRegistry> Registry) Mocks(bool withDefinition = true)
    {
        var registry = new Mock<IGridDataProviderRegistry>();
        registry.Setup(x => x.IsRegistered(It.IsAny<string?>())).Returns(true);
        var repo = new Mock<IDataTableRepository>();
        if (withDefinition)
            repo.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<DataTableDefinitionDto>.Success(Definition()));
        return (repo, registry);
    }

    private static SaveDataTableViewRequestDto BodyOf(DataTableViewConfigurationDto? config = null, bool shared = false) =>
        new() { Name = "View A", Description = "d", Configuration = config ?? new DataTableViewConfigurationDto(), IsShared = shared };

    public static IEnumerable<object[]> RejectedConfigs()
    {
        yield return [new DataTableViewConfigurationDto { SchemaVersion = 2 }, true];
        yield return [new DataTableViewConfigurationDto { Density = "   " }, true];
        yield return [new DataTableViewConfigurationDto { Density = "dense" }, true];
        yield return [new DataTableViewConfigurationDto { PageSize = 0 }, true];
        yield return [new DataTableViewConfigurationDto { PageSize = 101 }, true];
        yield return [new DataTableViewConfigurationDto { Search = "sun" }, false];
        yield return [new DataTableViewConfigurationDto { Columns = [null!] }, true];
        yield return [new DataTableViewConfigurationDto { Columns = [new DataTableColumnPreferenceDto { Key = "Missing", Order = 1 }] }, true];
        yield return [new DataTableViewConfigurationDto { Columns = [new DataTableColumnPreferenceDto { Key = "Date", Order = 1 }, new DataTableColumnPreferenceDto { Key = "date", Order = 2 }] }, true];
        yield return [new DataTableViewConfigurationDto { Columns = [new DataTableColumnPreferenceDto { Key = "Date", Order = 1 }, new DataTableColumnPreferenceDto { Key = "Summary", Order = 1 }] }, true];
        yield return [new DataTableViewConfigurationDto { Columns = [new DataTableColumnPreferenceDto { Key = "Date", Order = 1, Width = 99 }] }, true];
        yield return [new DataTableViewConfigurationDto { Columns = [new DataTableColumnPreferenceDto { Key = "Date", Order = 1, Width = 201 }] }, true];
        yield return [new DataTableViewConfigurationDto { Columns = [new DataTableColumnPreferenceDto { Key = "Date", Order = 1, Pinned = "middle" }] }, true];
        yield return [new DataTableViewConfigurationDto { Sorting = [null!] }, true];
        yield return [new DataTableViewConfigurationDto { Sorting = [new DataTableSortDto { Id = "Fixed" }] }, true];
        yield return [new DataTableViewConfigurationDto { Sorting = [new DataTableSortDto { Id = "Date" }, new DataTableSortDto { Id = "DATE" }] }, true];
        yield return [new DataTableViewConfigurationDto { Filters = [new DataTableFilterDto { Id = "Fixed", Operator = "equals", Value = J("\"x\"") }] }, true];
        yield return [new DataTableViewConfigurationDto { Filters = [new DataTableFilterDto { Id = "Summary", Operator = "greaterThan", Value = J("\"x\"") }] }, true];
        yield return [new DataTableViewConfigurationDto { Filters = [new DataTableFilterDto { Id = "TemperatureC", Operator = "between", Value = J("[10]") }] }, true];
    }

    [Theory]
    [MemberData(nameof(RejectedConfigs))]
    public async Task Create_RejectedConfig_Returns400WithoutSaving(DataTableViewConfigurationDto config, bool globalSearch)
    {
        var registry = new Mock<IGridDataProviderRegistry>();
        registry.Setup(x => x.IsRegistered("WeatherForecasts")).Returns(true);
        var repo = new Mock<IDataTableRepository>();
        repo.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Success(Definition(globalSearch)));
        var handler = new CreateDataTableViewCommandHandler(repo.Object, registry.Object);

        var result = await handler.Handle(new CreateDataTableViewCommand("WeatherForecasts", 7, BodyOf(config)), Token);

        var error = result.ShouldFail().Error;
        error.Code.Should().Be("INVALID_VIEW_CONFIGURATION");
        ResultStatus.Map(error).Should().Be(400);
        repo.Verify(x => x.CreateUserViewAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<DataTableViewConfigurationDto>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(1, "comfortable", "left", 100)]
    [InlineData(100, "spacious", "right", 200)]
    [InlineData(1, "compact", null, null)]
    public async Task Create_AcceptedBoundaries_Saves(int pageSize, string density, string? pinned, int? expectedWidth)
    {
        var (repo, registry) = Mocks();
        repo.Setup(x => x.CreateUserViewAsync(7, "WeatherForecasts", "View A", "d", It.IsAny<DataTableViewConfigurationDto>(), false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableViewDto>.Success(View()));
        var handler = new CreateDataTableViewCommandHandler(repo.Object, registry.Object);
        var config = new DataTableViewConfigurationDto
        {
            PageSize = pageSize, Density = density,
            Columns = [new DataTableColumnPreferenceDto { Key = "Date", Order = 0, Width = expectedWidth, Pinned = pinned }],
            Filters = [new DataTableFilterDto { Id = "Date", Operator = "isToday" }],
            Sorting = [new DataTableSortDto { Id = "Date" }]
        };

        var result = await handler.Handle(new CreateDataTableViewCommand("WeatherForecasts", 7, BodyOf(config)), Token);

        result.ShouldSucceed();
        repo.Verify(x => x.CreateUserViewAsync(7, "WeatherForecasts", "View A", "d", It.IsAny<DataTableViewConfigurationDto>(), false, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Create_NullPayloadOrNullConfigurationOrEmptyDefinition_RejectedWithoutSaving()
    {
        var (repo, registry) = Mocks();
        var handler = new CreateDataTableViewCommandHandler(repo.Object, registry.Object);
        (await handler.Handle(new CreateDataTableViewCommand("WeatherForecasts", 7, null!), Token))
            .ShouldFail().Error.Code.Should().Be("INVALID_VIEW_CONFIGURATION");
        (await handler.Handle(new CreateDataTableViewCommand("WeatherForecasts", 7, new SaveDataTableViewRequestDto { Name = "v", Configuration = null }), Token))
            .ShouldFail().Error.Code.Should().Be("INVALID_VIEW_CONFIGURATION");
        repo.VerifyNoOtherCalls();

        var registryEmpty = new Mock<IGridDataProviderRegistry>();
        registryEmpty.Setup(x => x.IsRegistered("WeatherForecasts")).Returns(true);
        var repoEmpty = new Mock<IDataTableRepository>();
        var emptyDef = new DataTableDefinitionDto("WeatherForecasts", "t", null, 1, 20, 100, "comfortable",
            new DataTableCapabilitiesDto(true, true, true, true, true, true, false), []);
        repoEmpty.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Success(emptyDef));
        var emptyHandler = new CreateDataTableViewCommandHandler(repoEmpty.Object, registryEmpty.Object);
        (await emptyHandler.Handle(new CreateDataTableViewCommand("WeatherForecasts", 7, BodyOf()), Token))
            .ShouldFail().Error.Code.Should().Be("TABLE_NOT_FOUND");
        repoEmpty.Verify(x => x.CreateUserViewAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<DataTableViewConfigurationDto>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SharedCreateAndUpdate_Reject400_WithZeroRepositoryCalls()
    {
        var repo = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var registry = new Mock<IGridDataProviderRegistry>();
        registry.Setup(x => x.IsRegistered("WeatherForecasts")).Returns(true);

        var create = await new CreateDataTableViewCommandHandler(repo.Object, registry.Object)
            .Handle(new CreateDataTableViewCommand("WeatherForecasts", 7, BodyOf(shared: true)), Token);
        var update = await new UpdateDataTableViewCommandHandler(repo.Object, registry.Object)
            .Handle(new UpdateDataTableViewCommand("WeatherForecasts", 7, 5, BodyOf(shared: true)), Token);

        create.ShouldFail().Error.Code.Should().Be("VIEW_SHARING_NOT_SUPPORTED");
        update.ShouldFail().Error.Code.Should().Be("VIEW_SHARING_NOT_SUPPORTED");
        ResultStatus.Map(create.ShouldFail().Error).Should().Be(400);
        repo.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ByIdHandlers_CrossTableMismatchAndMissingView_Return404WithoutMutation()
    {
        var (repo, registry) = Mocks();
        repo.Setup(x => x.GetUserViewByIdAsync(7, 5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableViewDto>.Success(View(tableKey: "OtherGrid")));
        repo.Setup(x => x.GetUserViewByIdAsync(7, 6, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableViewDto>.Failure(DataTableErrors.ViewNotFound()));

        foreach (var id in new[] { 5, 6 })
        {
            (await new GetDataTableViewQueryHandler(repo.Object, registry.Object).Handle(new GetDataTableViewQuery("WeatherForecasts", 7, id), Token))
                .ShouldFail().Error.Code.Should().Be("VIEW_NOT_FOUND");
            (await new UpdateDataTableViewCommandHandler(repo.Object, registry.Object).Handle(new UpdateDataTableViewCommand("WeatherForecasts", 7, id, BodyOf()), Token))
                .ShouldFail().Error.Code.Should().Be("VIEW_NOT_FOUND");
            (await new DeleteDataTableViewCommandHandler(repo.Object, registry.Object).Handle(new DeleteDataTableViewCommand("WeatherForecasts", 7, id), Token))
                .ShouldFail().Error.Code.Should().Be("VIEW_NOT_FOUND");
            (await new SetDefaultDataTableViewCommandHandler(repo.Object, registry.Object).Handle(new SetDefaultDataTableViewCommand("WeatherForecasts", 7, id), Token))
                .ShouldFail().Error.Code.Should().Be("VIEW_NOT_FOUND");
        }

        repo.Verify(x => x.UpdateUserViewAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<DataTableViewConfigurationDto>(), It.IsAny<CancellationToken>()), Times.Never);
        repo.Verify(x => x.DeleteUserViewAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        repo.Verify(x => x.SetDefaultUserViewAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        repo.Verify(x => x.GetDefinitionAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateOwnedView_InvalidConfigOrTableMismatch_NoUpdate()
    {
        var (repo, registry) = Mocks();
        repo.Setup(x => x.GetUserViewByIdAsync(7, 5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableViewDto>.Success(View()));
        var handler = new UpdateDataTableViewCommandHandler(repo.Object, registry.Object);
        var invalid = await handler.Handle(new UpdateDataTableViewCommand("WeatherForecasts", 7, 5,
            BodyOf(new DataTableViewConfigurationDto { PageSize = 101 })), Token);
        invalid.ShouldFail().Error.Code.Should().Be("INVALID_VIEW_CONFIGURATION");
        repo.Verify(x => x.UpdateUserViewAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<DataTableViewConfigurationDto>(), It.IsAny<CancellationToken>()), Times.Never);

        repo.Setup(x => x.UpdateUserViewAsync(7, 5, "View A", "d", It.IsAny<DataTableViewConfigurationDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableViewDto>.Success(View()));
        (await handler.Handle(new UpdateDataTableViewCommand("WeatherForecasts", 7, 5, BodyOf()), Token)).ShouldSucceed();
        repo.Verify(x => x.UpdateUserViewAsync(7, 5, "View A", "d", It.IsAny<DataTableViewConfigurationDto>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void ErrorTaxonomy_AndExactDtoShape()
    {
        DataTableErrors.ViewNotFound().Code.Should().Be("VIEW_NOT_FOUND");
        DataTableErrors.ViewNameConflict().Code.Should().Be("VIEW_NAME_CONFLICT");
        DataTableErrors.ViewSharingNotSupported().Code.Should().Be("VIEW_SHARING_NOT_SUPPORTED");
        DataTableErrors.InvalidViewConfiguration().Code.Should().Be("INVALID_VIEW_CONFIGURATION");
        ResultStatus.Map(DataTableErrors.ViewNotFound()).Should().Be(404);
        ResultStatus.Map(DataTableErrors.ViewNameConflict()).Should().Be(409);
        ResultStatus.Map(DataTableErrors.ViewSharingNotSupported()).Should().Be(400);
        ResultStatus.Map(DataTableErrors.InvalidViewConfiguration()).Should().Be(400);

        var json = JsonSerializer.Serialize(View(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        using var doc = JsonDocument.Parse(json);
        doc.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(x => x).Should().BeEquivalentTo(
            ["configuration", "createdAt", "description", "id", "isDefault", "isShared", "name", "tableKey", "updatedAt"]);
        doc.RootElement.GetProperty("configuration").EnumerateObject().Select(p => p.Name).OrderBy(x => x).Should().BeEquivalentTo(
            ["columns", "density", "filters", "pageSize", "schemaVersion", "search", "sorting"]);
        json.Should().NotContainEquivalentOf("filterOptionsSource");
    }

    [Fact]
    public void ViewShapeValidator_NameWhitespaceAndBounds()
    {
        var v = new DataTableViewRequestShapeValidator();
        v.TestValidate(new SaveDataTableViewRequestDto { Name = "   ", Configuration = new DataTableViewConfigurationDto() }).IsValid.Should().BeFalse();
        v.TestValidate(new SaveDataTableViewRequestDto { Name = new string('n', 100), Configuration = new DataTableViewConfigurationDto() }).IsValid.Should().BeTrue();
        v.TestValidate(new SaveDataTableViewRequestDto { Name = new string('n', 101), Configuration = new DataTableViewConfigurationDto() }).IsValid.Should().BeFalse();
        v.TestValidate(new SaveDataTableViewRequestDto { Name = "v", Description = new string('d', 501), Configuration = new DataTableViewConfigurationDto() }).IsValid.Should().BeFalse();
        v.TestValidate(new SaveDataTableViewRequestDto { Name = "v", Configuration = new DataTableViewConfigurationDto { Filters = null, Sorting = null, Columns = null } }).IsValid.Should().BeTrue();
        new CreateDataTableViewCommandValidator().TestValidate(new CreateDataTableViewCommand("WeatherForecasts", 1, null!)).ShouldHaveValidationErrorFor(x => x.Request);
        new UpdateDataTableViewCommandValidator().TestValidate(new UpdateDataTableViewCommand("WeatherForecasts", 1, 0, BodyOf())).ShouldHaveValidationErrorFor(x => x.Id);
    }
}
