using System.Text.Json;
using Arquitectura.Tests.Persistence;
using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.AspNetCore;
using FluentAssertions;
using Moq;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Features.DataTable.Handlers;
using Modules.DataTable.Features.DataTable.Validators;
using Modules.DataTable.Infrastructure.Persistence;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public class DataTablePreferencesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static DataTableColumnDefinitionDto Column(
        string key,
        string dataType,
        bool sortable,
        bool filterable,
        int? minWidth = null,
        int? maxWidth = null) =>
        new(
            Key: key,
            Title: key,
            Description: null,
            DataType: dataType,
            Renderer: null,
            Format: null,
            DefaultVisible: true,
            Order: 1,
            Width: null,
            MinWidth: minWidth,
            MaxWidth: maxWidth,
            Alignment: null,
            Sortable: sortable,
            Filterable: filterable,
            Searchable: false,
            Resizable: true,
            Reorderable: true,
            Pinnable: true,
            AlwaysVisible: false,
            FilterType: null,
            AllowedOperators: ["equals"],
            DefaultValue: null,
            Metadata: null);

    private static DataTableDefinitionDto Definition() =>
        new(
            TableKey: "WeatherForecasts",
            Title: "Pronósticos del tiempo",
            Description: null,
            DefinitionVersion: 1,
            DefaultPageSize: 20,
            MaxPageSize: 100,
            DefaultDensity: "comfortable",
            Capabilities: new DataTableCapabilitiesDto(true, true, true, true, true, true, false),
            Columns:
            [
                Column("Id", "integer", true, false, 60, 120),
                Column("Date", "date", true, true, 100, 200),
                Column("TemperatureC", "number", true, true),
                Column("Summary", "string", true, true, 140, 400),
                Column("Fixed", "string", false, false)
            ]);

    private static DataTablePreferencesDto ValidPreferences() =>
        new()
        {
            Columns =
            [
                new DataTableColumnPreferenceDto { Key = "Date", Visible = true, Order = 1, Width = 140, Pinned = "left" },
                new DataTableColumnPreferenceDto { Key = "Summary", Visible = false, Order = 2, Width = null, Pinned = null }
            ],
            Sorting = [new DataTableSortDto { Id = "Date", Desc = true }],
            Density = "compact",
            PageSize = 25
        };

    private static DataTablePreferencesResponseDto ValidResponse() =>
        new()
        {
            SchemaVersion = 1,
            Revision = 1,
            UpdatedAt = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc),
            Preferences = ValidPreferences()
        };

    private static (Mock<IDataTableRepository> Repository, Mock<IGridDataProviderRegistry> Registry) Mocks(
        DataTableDefinitionDto? definition = null)
    {
        var registry = new Mock<IGridDataProviderRegistry>();
        registry.Setup(x => x.IsRegistered("WeatherForecasts")).Returns(true);

        var repository = new Mock<IDataTableRepository>();
        if (definition is not null)
        {
            repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<DataTableDefinitionDto>.Success(definition));
        }

        return (repository, registry);
    }

    [Fact]
    public void SavePreferencesValidator_RejectsInvalidShape()
    {
        var validator = new SaveDataTablePreferencesCommandValidator();

        validator.TestValidate(new SaveDataTablePreferencesCommand("WeatherForecasts", 1, null!))
            .IsValid.Should().BeFalse();
        validator.TestValidate(new SaveDataTablePreferencesCommand(
                "WeatherForecasts",
                1,
                new SaveDataTablePreferencesRequestDto { SchemaVersion = 2, Preferences = ValidPreferences() }))
            .IsValid.Should().BeFalse();
        validator.TestValidate(new SaveDataTablePreferencesCommand(
                "WeatherForecasts",
                1,
                new SaveDataTablePreferencesRequestDto { ExpectedRevision = -1, Preferences = ValidPreferences() }))
            .IsValid.Should().BeFalse();
        validator.TestValidate(new SaveDataTablePreferencesCommand(
                "WeatherForecasts",
                1,
                new SaveDataTablePreferencesRequestDto { Preferences = null }))
            .IsValid.Should().BeFalse();
        validator.TestValidate(new SaveDataTablePreferencesCommand(
                "WeatherForecasts",
                1,
                new SaveDataTablePreferencesRequestDto
                {
                    Preferences = new DataTablePreferencesDto { Columns = null!, Sorting = [] }
                }))
            .IsValid.Should().BeFalse();
        validator.TestValidate(new SaveDataTablePreferencesCommand(
                "WeatherForecasts",
                1,
                new SaveDataTablePreferencesRequestDto
                {
                    Preferences = new DataTablePreferencesDto { Columns = [], Sorting = null! }
                }))
            .IsValid.Should().BeFalse();
        validator.TestValidate(new SaveDataTablePreferencesCommand(
                "WeatherForecasts",
                1,
                new SaveDataTablePreferencesRequestDto
                {
                    Preferences = new DataTablePreferencesDto { Columns = [null!], Sorting = [] }
                }))
            .IsValid.Should().BeFalse();
        validator.TestValidate(new SaveDataTablePreferencesCommand(
                "WeatherForecasts",
                1,
                new SaveDataTablePreferencesRequestDto
                {
                    Preferences = new DataTablePreferencesDto { Columns = [], Sorting = [null!] }
                }))
            .IsValid.Should().BeFalse();
        validator.TestValidate(new SaveDataTablePreferencesCommand(
                "WeatherForecasts",
                1,
                new SaveDataTablePreferencesRequestDto
                {
                    Preferences = new DataTablePreferencesDto { Columns = [], Sorting = [], Density = string.Empty }
                }))
            .IsValid.Should().BeFalse();
        validator.TestValidate(new SaveDataTablePreferencesCommand(
                "WeatherForecasts",
                1,
                new SaveDataTablePreferencesRequestDto
                {
                    Preferences = new DataTablePreferencesDto { Columns = [], Sorting = [], PageSize = 0 }
                }))
            .IsValid.Should().BeFalse();
        validator.TestValidate(new SaveDataTablePreferencesCommand(
                "WeatherForecasts",
                1,
                new SaveDataTablePreferencesRequestDto { Preferences = ValidPreferences() }))
            .IsValid.Should().BeTrue();
    }

    [Fact]
    public void GetAndDeletePreferencesValidators_RequireTableKey()
    {
        new GetDataTablePreferencesQueryValidator()
            .TestValidate(new GetDataTablePreferencesQuery(string.Empty, 1))
            .ShouldHaveValidationErrorFor(x => x.TableKey);
        new DeleteDataTablePreferencesCommandValidator()
            .TestValidate(new DeleteDataTablePreferencesCommand(string.Empty, 1))
            .ShouldHaveValidationErrorFor(x => x.TableKey);
    }

    [Fact]
    public async Task GetPreferences_RegisteredTable_DelegatesToRepository()
    {
        var (repository, registry) = Mocks();
        var envelope = ValidResponse();
        repository.Setup(x => x.GetUserPreferencesAsync(7, "WeatherForecasts", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTablePreferencesResponseDto>.Success(envelope));
        var handler = new GetDataTablePreferencesQueryHandler(repository.Object, registry.Object);

        var result = await handler.Handle(new GetDataTablePreferencesQuery("WeatherForecasts", 7), Token);

        var response = result.ShouldSucceed();
        response.Revision.Should().Be(1);
        response.Preferences!.PageSize.Should().Be(25);
        repository.Verify(x => x.GetUserPreferencesAsync(7, "WeatherForecasts", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetPreferences_UnregisteredTable_ReturnsNotFoundWithoutCallingRepository()
    {
        var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var registry = new Mock<IGridDataProviderRegistry>();
        registry.Setup(x => x.IsRegistered("Users")).Returns(false);
        var handler = new GetDataTablePreferencesQueryHandler(repository.Object, registry.Object);

        var result = await handler.Handle(new GetDataTablePreferencesQuery("Users", 7), Token);

        var error = result.ShouldFail();
        error.Error.Code.Should().Be("TABLE_NOT_FOUND");
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SavePreferences_ValidDocument_SavesAndReturnsRevision()
    {
        var (repository, registry) = Mocks(Definition());
        repository.Setup(x => x.SaveUserPreferencesAsync(
                7,
                "WeatherForecasts",
                1,
                0,
                It.IsAny<DataTablePreferencesDto>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTablePreferencesResponseDto>.Success(ValidResponse()));
        var handler = new SaveDataTablePreferencesCommandHandler(repository.Object, registry.Object);

        var result = await handler.Handle(
            new SaveDataTablePreferencesCommand(
                "WeatherForecasts",
                7,
                new SaveDataTablePreferencesRequestDto
                {
                    SchemaVersion = 1,
                    ExpectedRevision = 0,
                    Preferences = ValidPreferences()
                }),
            Token);

        var response = result.ShouldSucceed();
        response.Revision.Should().Be(1);
        repository.Verify(
            x => x.SaveUserPreferencesAsync(
                7,
                "WeatherForecasts",
                1,
                0,
                It.IsAny<DataTablePreferencesDto>(),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task SavePreferences_UnregisteredTable_ReturnsNotFoundWithoutCallingRepository()
    {
        var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var registry = new Mock<IGridDataProviderRegistry>();
        registry.Setup(x => x.IsRegistered("Users")).Returns(false);
        var handler = new SaveDataTablePreferencesCommandHandler(repository.Object, registry.Object);

        var result = await handler.Handle(
            new SaveDataTablePreferencesCommand(
                "Users",
                7,
                new SaveDataTablePreferencesRequestDto { Preferences = ValidPreferences() }),
            Token);

        var error = result.ShouldFail();
        error.Error.Code.Should().Be("TABLE_NOT_FOUND");
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SavePreferences_MissingOrEmptyDefinition_ReturnsNotFound()
    {
        var (repository, registry) = Mocks();
        repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Failure(DataTableErrors.TableNotFound("WeatherForecasts")));
        var handler = new SaveDataTablePreferencesCommandHandler(repository.Object, registry.Object);
        var command = new SaveDataTablePreferencesCommand(
            "WeatherForecasts",
            7,
            new SaveDataTablePreferencesRequestDto { Preferences = ValidPreferences() });

        var missing = await handler.Handle(command, Token);
        missing.ShouldFail().Error.Code.Should().Be("TABLE_NOT_FOUND");
        repository.Verify(
            x => x.SaveUserPreferencesAsync(
                It.IsAny<int>(),
                It.IsAny<string>(),
                It.IsAny<int>(),
                It.IsAny<int>(),
                It.IsAny<DataTablePreferencesDto>(),
                It.IsAny<CancellationToken>()),
            Times.Never);

        var (emptyRepository, emptyRegistry) = Mocks(Definition() with { Columns = [] });
        var emptyHandler = new SaveDataTablePreferencesCommandHandler(emptyRepository.Object, emptyRegistry.Object);
        var empty = await emptyHandler.Handle(command, Token);
        empty.ShouldFail().Error.Code.Should().Be("TABLE_NOT_FOUND");
        emptyRepository.Verify(
            x => x.SaveUserPreferencesAsync(
                It.IsAny<int>(),
                It.IsAny<string>(),
                It.IsAny<int>(),
                It.IsAny<int>(),
                It.IsAny<DataTablePreferencesDto>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    private static DataTablePreferencesDto InvalidPreferencesCases(string testCase) => testCase switch
    {
        "NullColumns" => new DataTablePreferencesDto { Columns = null!, Sorting = [] },
        "NullSorting" => new DataTablePreferencesDto { Columns = [], Sorting = null! },
        "NullColumn" => new DataTablePreferencesDto { Columns = [null!], Sorting = [] },
        "NullSort" => new DataTablePreferencesDto { Columns = [], Sorting = [null!] },
        "UnknownDensity" => new DataTablePreferencesDto { Columns = [], Sorting = [], Density = "dense" },
        "PageAboveMax" => new DataTablePreferencesDto { Columns = [], Sorting = [], PageSize = 101 },
        "UnknownColumn" => new DataTablePreferencesDto { Columns = [new DataTableColumnPreferenceDto { Key = "Missing", Order = 1 }], Sorting = [] },
        "DuplicateColumnCase" => new DataTablePreferencesDto { Columns = [new DataTableColumnPreferenceDto { Key = "Date", Order = 1 }, new DataTableColumnPreferenceDto { Key = "date", Order = 2 }], Sorting = [] },
        "DuplicateOrder" => new DataTablePreferencesDto { Columns = [new DataTableColumnPreferenceDto { Key = "Date", Order = 1 }, new DataTableColumnPreferenceDto { Key = "Summary", Order = 1 }], Sorting = [] },
        "WidthBelowMin" => new DataTablePreferencesDto { Columns = [new DataTableColumnPreferenceDto { Key = "Date", Order = 1, Width = 99 }], Sorting = [] },
        "WidthAboveMax" => new DataTablePreferencesDto { Columns = [new DataTableColumnPreferenceDto { Key = "Date", Order = 1, Width = 201 }], Sorting = [] },
        "WidthZero" => new DataTablePreferencesDto { Columns = [new DataTableColumnPreferenceDto { Key = "Date", Order = 1, Width = 0 }], Sorting = [] },
        "UnknownPin" => new DataTablePreferencesDto { Columns = [new DataTableColumnPreferenceDto { Key = "Date", Order = 1, Pinned = "middle" }], Sorting = [] },
        "UnknownSort" => new DataTablePreferencesDto { Columns = [], Sorting = [new DataTableSortDto { Id = "Missing" }] },
        "UnsortableColumn" => new DataTablePreferencesDto { Columns = [], Sorting = [new DataTableSortDto { Id = "Fixed" }] },
        "DuplicateSortCase" => new DataTablePreferencesDto { Columns = [], Sorting = [new DataTableSortDto { Id = "Date" }, new DataTableSortDto { Id = "date", Desc = true }] },
        _ => throw new ArgumentOutOfRangeException(nameof(testCase))
    };

    [Theory]
    [InlineData("NullColumns")]
    [InlineData("NullSorting")]
    [InlineData("NullColumn")]
    [InlineData("NullSort")]
    [InlineData("UnknownDensity")]
    [InlineData("PageAboveMax")]
    [InlineData("UnknownColumn")]
    [InlineData("DuplicateColumnCase")]
    [InlineData("DuplicateOrder")]
    [InlineData("WidthBelowMin")]
    [InlineData("WidthAboveMax")]
    [InlineData("WidthZero")]
    [InlineData("UnknownPin")]
    [InlineData("UnknownSort")]
    [InlineData("UnsortableColumn")]
    [InlineData("DuplicateSortCase")]
    public async Task SavePreferences_InvalidDocument_ReturnsInvalidPreferencesWithoutSaving(string testCase)
    {
        var preferences = InvalidPreferencesCases(testCase);
        var (repository, registry) = Mocks(Definition());
        var handler = new SaveDataTablePreferencesCommandHandler(repository.Object, registry.Object);

        var result = await handler.Handle(
            new SaveDataTablePreferencesCommand(
                "WeatherForecasts",
                7,
                new SaveDataTablePreferencesRequestDto { SchemaVersion = 1, ExpectedRevision = 0, Preferences = preferences }),
            Token);

        var error = result.ShouldFail();
        error.Error.Code.Should().Be("INVALID_PREFERENCES");
        error.Error.Type.Should().Be(ErrorType.Validation);
        repository.Verify(
            x => x.SaveUserPreferencesAsync(
                It.IsAny<int>(),
                It.IsAny<string>(),
                It.IsAny<int>(),
                It.IsAny<int>(),
                It.IsAny<DataTablePreferencesDto>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task SavePreferences_NullRequestOrPreferences_ReturnsInvalidPreferences()
    {
        var (repository, registry) = Mocks(Definition());
        var handler = new SaveDataTablePreferencesCommandHandler(repository.Object, registry.Object);

        var nullPreferences = await handler.Handle(
            new SaveDataTablePreferencesCommand(
                "WeatherForecasts",
                7,
                new SaveDataTablePreferencesRequestDto { Preferences = null }),
            Token);
        nullPreferences.ShouldFail().Error.Code.Should().Be("INVALID_PREFERENCES");
    }

    [Fact]
    public async Task RequireValueDoesNotReplaceEarlierTableFailureAndRejectsNullOnRegisteredTable()
    {
        var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var registry = new Mock<IGridDataProviderRegistry>(MockBehavior.Strict);
        registry.Setup(x => x.IsRegistered("Unknown")).Returns(false);
        registry.Setup(x => x.IsRegistered("WeatherForecasts")).Returns(true);
        var preferences = new SaveDataTablePreferencesCommandHandler(repository.Object, registry.Object);
        var create = new CreateDataTableViewCommandHandler(repository.Object, registry.Object);
        var update = new UpdateDataTableViewCommandHandler(repository.Object, registry.Object);

        (await preferences.Handle(new("Unknown", 7, null!), Token)).ShouldFail().Error.Code.Should().Be("TABLE_NOT_FOUND");
        (await create.Handle(new("Unknown", 7, null!), Token)).ShouldFail().Error.Code.Should().Be("TABLE_NOT_FOUND");
        (await update.Handle(new("Unknown", 7, 5, null!), Token)).ShouldFail().Error.Code.Should().Be("TABLE_NOT_FOUND");
        (await preferences.Handle(new("WeatherForecasts", 7, null!), Token)).ShouldFail().Error.Code.Should().Be("INVALID_PREFERENCES");
        (await create.Handle(new("WeatherForecasts", 7, null!), Token)).ShouldFail().Error.Code.Should().Be("INVALID_VIEW_CONFIGURATION");
        (await update.Handle(new("WeatherForecasts", 7, 5, null!), Token)).ShouldFail().Error.Code.Should().Be("INVALID_VIEW_CONFIGURATION");
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SavePreferences_Conflict_ReturnsConflictErrorMappedTo409()
    {
        var (repository, registry) = Mocks(Definition());
        repository.Setup(x => x.SaveUserPreferencesAsync(
                7,
                "WeatherForecasts",
                1,
                2,
                It.IsAny<DataTablePreferencesDto>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTablePreferencesResponseDto>.Failure(DataTableErrors.PreferencesConflict(4)));
        var handler = new SaveDataTablePreferencesCommandHandler(repository.Object, registry.Object);

        var result = await handler.Handle(
            new SaveDataTablePreferencesCommand(
                "WeatherForecasts",
                7,
                new SaveDataTablePreferencesRequestDto { SchemaVersion = 1, ExpectedRevision = 2, Preferences = ValidPreferences() }),
            Token);

        var error = result.ShouldFail();
        error.Error.Code.Should().Be("PREFERENCES_CONFLICT");
        error.Error.Type.Should().Be(ErrorType.Conflict);
        ResultStatus.Map(error.Error).Should().Be(409);
        error.Error.Message.Should().Contain("4");
    }

    [Fact]
    public async Task DeletePreferences_RegisteredAndUnregisteredTables_DelegateOrReject()
    {
        var (repository, registry) = Mocks();
        repository.Setup(x => x.DeleteUserPreferencesAsync(7, "WeatherForecasts", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());
        var handler = new DeleteDataTablePreferencesCommandHandler(repository.Object, registry.Object);

        var result = await handler.Handle(new DeleteDataTablePreferencesCommand("WeatherForecasts", 7), Token);

        result.ShouldSucceed();
        repository.Verify(x => x.DeleteUserPreferencesAsync(7, "WeatherForecasts", It.IsAny<CancellationToken>()), Times.Once);

        var strictRepository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var deniedRegistry = new Mock<IGridDataProviderRegistry>();
        deniedRegistry.Setup(x => x.IsRegistered("Users")).Returns(false);
        var deniedHandler = new DeleteDataTablePreferencesCommandHandler(strictRepository.Object, deniedRegistry.Object);
        var denied = await deniedHandler.Handle(new DeleteDataTablePreferencesCommand("Users", 7), Token);
        denied.ShouldFail().Error.Code.Should().Be("TABLE_NOT_FOUND");
        strictRepository.VerifyNoOtherCalls();
    }

    [Fact]
    public void PreferencesEnvelope_SerializesEmptyAndStoredShapes()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var empty = new DataTablePreferencesResponseDto();
        using var emptyDoc = JsonDocument.Parse(JsonSerializer.Serialize(empty, options));
        emptyDoc.RootElement.GetProperty("schemaVersion").GetInt32().Should().Be(1);
        emptyDoc.RootElement.GetProperty("revision").GetInt32().Should().Be(0);
        emptyDoc.RootElement.GetProperty("updatedAt").ValueKind.Should().Be(JsonValueKind.Null);
        emptyDoc.RootElement.GetProperty("preferences").ValueKind.Should().Be(JsonValueKind.Null);

        using var storedDoc = JsonDocument.Parse(JsonSerializer.Serialize(ValidResponse(), options));
        var preferences = storedDoc.RootElement.GetProperty("preferences");
        preferences.GetProperty("density").GetString().Should().Be("compact");
        preferences.GetProperty("pageSize").GetInt32().Should().Be(25);
        var column = preferences.GetProperty("columns")[0];
        column.GetProperty("key").GetString().Should().Be("Date");
        column.GetProperty("visible").GetBoolean().Should().BeTrue();
        column.GetProperty("order").GetInt32().Should().Be(1);
        column.GetProperty("width").GetInt32().Should().Be(140);
        column.GetProperty("pinned").GetString().Should().Be("left");
        preferences.GetProperty("sorting")[0].GetProperty("id").GetString().Should().Be("Date");
        preferences.GetProperty("sorting")[0].GetProperty("desc").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task RepositoryPreferencesFailures_ReturnModuleCodes()
    {
        var getLogger = new RecordingLogger<DataTableRepository>();
        var getRepository = new DataTableRepository(new ThrowingConnectionFactory(), getLogger);
        var getResult = await getRepository.GetUserPreferencesAsync(7, "WeatherForecasts", Token);
        getResult.ShouldFail().Code.Should().Be("CONFIG_ERROR");

        var saveLogger = new RecordingLogger<DataTableRepository>();
        var saveRepository = new DataTableRepository(new ThrowingConnectionFactory(), saveLogger);
        var saveResult = await saveRepository.SaveUserPreferencesAsync(
            7,
            "WeatherForecasts",
            1,
            0,
            ValidPreferences(),
            Token);
        saveResult.ShouldFail().Code.Should().Be("SAVE_CONFIG_ERROR");
    }
    [Theory]
    [InlineData("comfortable", "left", 1, 100)]
    [InlineData("compact", "right", 100, 200)]
    [InlineData("spacious", "RIGHT", 20, 140)]
    public async Task SavePreferences_AcceptsDocumentedDensitiesPinsAndInclusiveBounds(
        string density, string pin, int pageSize, int width)
    {
        var definition = Definition();
        var preferences = new DataTablePreferencesDto
        {
            Density = density,
            PageSize = pageSize,
            Columns = [new() { Key = "date", Order = 1, Width = width, Pinned = pin }],
            Sorting = [new() { Id = "DATE", Desc = true }]
        };
        var response = new DataTablePreferencesResponseDto { Revision = 8, Preferences = preferences };
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var token = cts.Token;
        var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var registry = new Mock<IGridDataProviderRegistry>(MockBehavior.Strict);
        registry.Setup(x => x.IsRegistered("WeatherForecasts")).Returns(true);
        repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", token))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Success(definition));
        repository.Setup(x => x.SaveUserPreferencesAsync(7, "WeatherForecasts", 1, 7, preferences, token))
            .ReturnsAsync(Result<DataTablePreferencesResponseDto>.Success(response));

        var handler = new SaveDataTablePreferencesCommandHandler(repository.Object, registry.Object);
        var result = await handler.Handle(new("WeatherForecasts", 7,
            new() { ExpectedRevision = 7, Preferences = preferences }), token);
        result.ShouldSucceed().Should().BeSameAs(response);
        repository.Verify(x => x.GetDefinitionAsync("WeatherForecasts", token), Times.Once);
        repository.Verify(x => x.SaveUserPreferencesAsync(7, "WeatherForecasts", 1, 7, preferences, token), Times.Once);
        registry.Verify(x => x.IsRegistered("WeatherForecasts"), Times.Once);
        repository.VerifyNoOtherCalls();
        registry.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SavePreferences_RejectsZeroWidthEvenWithoutDefinitionMinWidth()
    {
        var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var registry = new Mock<IGridDataProviderRegistry>(MockBehavior.Strict);
        registry.Setup(x => x.IsRegistered("WeatherForecasts")).Returns(true);
        repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", Token))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Success(Definition()));
        var handler = new SaveDataTablePreferencesCommandHandler(repository.Object, registry.Object);

        var result = await handler.Handle(new("WeatherForecasts", 7, new()
        {
            Preferences = new() { Columns = [new() { Key = "TemperatureC", Order = 1, Width = 0 }] }
        }), Token);
        result.ShouldFail().Error.Code.Should().Be("INVALID_PREFERENCES");
        repository.Verify(x => x.GetDefinitionAsync("WeatherForecasts", Token), Times.Once);
        registry.Verify(x => x.IsRegistered("WeatherForecasts"), Times.Once);
        repository.VerifyNoOtherCalls();
        registry.VerifyNoOtherCalls();
    }

}
