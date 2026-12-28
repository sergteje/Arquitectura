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

public class DataTableViewsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static JsonElement Value(string json) => JsonDocument.Parse(json).RootElement.Clone();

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
            AllowedOperators: dataType == "string"
                ? ["equals", "contains", "isEmpty"]
                : dataType == "date"
                    ? ["equals", "before", "after", "between", "isToday", "isThisMonth"]
                    : ["equals", "between", "greaterThan"],
            DefaultValue: null,
            Metadata: null);

    private static DataTableDefinitionDto Definition(bool globalSearch = true) =>
        new(
            TableKey: "WeatherForecasts",
            Title: "Pronósticos del tiempo",
            Description: null,
            DefinitionVersion: 1,
            DefaultPageSize: 20,
            MaxPageSize: 100,
            DefaultDensity: "comfortable",
            Capabilities: new DataTableCapabilitiesDto(globalSearch, true, true, true, true, true, false),
            Columns:
            [
                Column("Id", "integer", true, false, 60, 120),
                Column("Date", "date", true, true, 100, 200),
                Column("TemperatureC", "number", true, true),
                Column("Summary", "string", true, true, 140, 400),
                Column("Fixed", "string", false, false)
            ]);

    private static DataTableViewConfigurationDto ValidConfiguration() =>
        new()
        {
            SchemaVersion = 1,
            Filters = [new DataTableFilterDto { Id = "Summary", Operator = "contains", Value = Value("\"sun\"") }],
            Search = "sun",
            Sorting = [new DataTableSortDto { Id = "Date", Desc = true }],
            Columns =
            [
                new DataTableColumnPreferenceDto { Key = "Date", Visible = true, Order = 1, Width = 140, Pinned = "left" },
                new DataTableColumnPreferenceDto { Key = "Summary", Visible = false, Order = 2, Width = null, Pinned = null }
            ],
            Density = "compact",
            PageSize = 25
        };

    private static DataTableViewDto SampleView(
        int id = 5,
        string tableKey = "WeatherForecasts",
        bool isDefault = false,
        DataTableViewConfigurationDto? configuration = null,
        bool isShared = false,
        bool isOwner = true) =>
        new(
            Id: id,
            TableKey: tableKey,
            Name: "My view",
            Description: "desc",
            Configuration: configuration ?? ValidConfiguration(),
            IsDefault: isDefault,
            IsShared: isShared,
            IsOwner: isOwner,
            CreatedAt: new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc),
            UpdatedAt: new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc));

    private static SaveDataTableViewRequestDto SaveRequest(
        bool isShared = false,
        DataTableViewConfigurationDto? configuration = null) =>
        new()
        {
            Name = "My view",
            Description = "desc",
            Configuration = configuration ?? ValidConfiguration(),
            IsShared = isShared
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
    public void ViewRequestShapeValidator_RejectsInvalidShape()
    {
        var validator = new DataTableViewRequestShapeValidator();

        validator.TestValidate(new SaveDataTableViewRequestDto { Name = string.Empty, Configuration = ValidConfiguration() })
            .IsValid.Should().BeFalse();
        validator.TestValidate(new SaveDataTableViewRequestDto { Name = new string('a', 101), Configuration = ValidConfiguration() })
            .IsValid.Should().BeFalse();
        validator.TestValidate(new SaveDataTableViewRequestDto
        {
            Name = "v",
            Description = new string('d', 501),
            Configuration = ValidConfiguration()
        }).IsValid.Should().BeFalse();
        validator.TestValidate(new SaveDataTableViewRequestDto { Name = "v", Configuration = null })
            .IsValid.Should().BeFalse();
        validator.TestValidate(new SaveDataTableViewRequestDto
        {
            Name = "v",
            Configuration = new DataTableViewConfigurationDto { SchemaVersion = 2 }
        }).IsValid.Should().BeFalse();
        validator.TestValidate(new SaveDataTableViewRequestDto
        {
            Name = "v",
            Configuration = new DataTableViewConfigurationDto { PageSize = 0 }
        }).IsValid.Should().BeFalse();
        validator.TestValidate(new SaveDataTableViewRequestDto
        {
            Name = "v",
            Configuration = new DataTableViewConfigurationDto { Filters = [null!] }
        }).IsValid.Should().BeFalse();
        validator.TestValidate(new SaveDataTableViewRequestDto
        {
            Name = "v",
            Configuration = new DataTableViewConfigurationDto { Filters = [new DataTableFilterDto { Id = string.Empty, Operator = "equals" }] }
        }).IsValid.Should().BeFalse();
        validator.TestValidate(new SaveDataTableViewRequestDto
        {
            Name = "v",
            Configuration = new DataTableViewConfigurationDto { Sorting = [null!] }
        }).IsValid.Should().BeFalse();
        validator.TestValidate(new SaveDataTableViewRequestDto
        {
            Name = "v",
            Configuration = new DataTableViewConfigurationDto { Sorting = [new DataTableSortDto { Id = string.Empty }] }
        }).IsValid.Should().BeFalse();
        validator.TestValidate(new SaveDataTableViewRequestDto
        {
            Name = "v",
            Configuration = new DataTableViewConfigurationDto { Columns = [null!] }
        }).IsValid.Should().BeFalse();
        validator.TestValidate(new SaveDataTableViewRequestDto
        {
            Name = "v",
            Configuration = new DataTableViewConfigurationDto { Columns = [new DataTableColumnPreferenceDto { Key = string.Empty }] }
        }).IsValid.Should().BeFalse();
        validator.TestValidate(new SaveDataTableViewRequestDto
        {
            Name = "v",
            Configuration = new DataTableViewConfigurationDto { Columns = [new DataTableColumnPreferenceDto { Key = "Date", Order = -1 }] }
        }).IsValid.Should().BeFalse();
        validator.TestValidate(new SaveDataTableViewRequestDto
        {
            Name = "v",
            Configuration = new DataTableViewConfigurationDto { Columns = [new DataTableColumnPreferenceDto { Key = "Date", Width = 0 }] }
        }).IsValid.Should().BeFalse();
        validator.TestValidate(new SaveDataTableViewRequestDto
        {
            Name = "v",
            Configuration = new DataTableViewConfigurationDto { Search = new string('s', DataTableLimits.MaxSearchLength + 1) }
        }).IsValid.Should().BeFalse();
        validator.TestValidate(new SaveDataTableViewRequestDto
        {
            Name = "v",
            Configuration = new DataTableViewConfigurationDto
            {
                Filters = Enumerable.Range(0, DataTableLimits.MaxFilters + 1)
                    .Select(i => new DataTableFilterDto { Id = "C" + i, Operator = "equals" })
                    .ToList()
            }
        }).IsValid.Should().BeFalse();
        validator.TestValidate(new SaveDataTableViewRequestDto
        {
            Name = "v",
            Configuration = new DataTableViewConfigurationDto
            {
                Sorting = Enumerable.Range(0, DataTableLimits.MaxSorting + 1)
                    .Select(i => new DataTableSortDto { Id = "C" + i })
                    .ToList()
            }
        }).IsValid.Should().BeFalse();
        validator.TestValidate(new SaveDataTableViewRequestDto
        {
            Name = "v",
            Configuration = new DataTableViewConfigurationDto
            {
                Search = new string('s', DataTableLimits.MaxSearchLength),
                Filters = Enumerable.Range(0, DataTableLimits.MaxFilters)
                    .Select(i => new DataTableFilterDto { Id = "C" + i, Operator = "equals" })
                    .ToList(),
                Sorting = Enumerable.Range(0, DataTableLimits.MaxSorting)
                    .Select(i => new DataTableSortDto { Id = "C" + i })
                    .ToList()
            }
        }).IsValid.Should().BeTrue();
        validator.TestValidate(SaveRequest()).IsValid.Should().BeTrue();
    }

    [Fact]
    public void ViewCommandAndQueryValidators_ValidateIdentity()
    {
        new GetDataTableViewsQueryValidator()
            .TestValidate(new GetDataTableViewsQuery(string.Empty, 1))
            .ShouldHaveValidationErrorFor(x => x.TableKey);
        new GetDataTableViewQueryValidator()
            .TestValidate(new GetDataTableViewQuery("WeatherForecasts", 1, 0))
            .ShouldHaveValidationErrorFor(x => x.Id);
        new CreateDataTableViewCommandValidator()
            .TestValidate(new CreateDataTableViewCommand(string.Empty, 1, SaveRequest()))
            .ShouldHaveValidationErrorFor(x => x.TableKey);
        new CreateDataTableViewCommandValidator()
            .TestValidate(new CreateDataTableViewCommand("WeatherForecasts", 1, SaveRequest()))
            .IsValid.Should().BeTrue();
        new UpdateDataTableViewCommandValidator()
            .TestValidate(new UpdateDataTableViewCommand("WeatherForecasts", 1, 0, SaveRequest()))
            .ShouldHaveValidationErrorFor(x => x.Id);
        new DeleteDataTableViewCommandValidator()
            .TestValidate(new DeleteDataTableViewCommand("WeatherForecasts", 1, 0))
            .ShouldHaveValidationErrorFor(x => x.Id);
        new SetDefaultDataTableViewCommandValidator()
            .TestValidate(new SetDefaultDataTableViewCommand("WeatherForecasts", 1, 0))
            .ShouldHaveValidationErrorFor(x => x.Id);
    }

    [Fact]
    public async Task ListViews_RegisteredDelegatesAndUnregisteredRejects()
    {
        var (repository, registry) = Mocks();
        repository.Setup(x => x.GetUserViewsAsync(7, "WeatherForecasts", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<List<DataTableViewDto>>.Success([SampleView()]));
        var handler = new GetDataTableViewsQueryHandler(repository.Object, registry.Object);

        var result = await handler.Handle(new GetDataTableViewsQuery("WeatherForecasts", 7), Token);

        result.ShouldSucceed().Should().ContainSingle().Which.Id.Should().Be(5);

        var strictRepository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var deniedRegistry = new Mock<IGridDataProviderRegistry>();
        deniedRegistry.Setup(x => x.IsRegistered("Users")).Returns(false);
        var deniedHandler = new GetDataTableViewsQueryHandler(strictRepository.Object, deniedRegistry.Object);
        var denied = await deniedHandler.Handle(new GetDataTableViewsQuery("Users", 7), Token);
        denied.ShouldFail().Error.Code.Should().Be("TABLE_NOT_FOUND");
        strictRepository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task GetViewById_RequiresMatchingOwnedTable()
    {
        var (repository, registry) = Mocks();
        repository.Setup(x => x.GetUserViewByIdAsync(7, 5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableViewDto>.Success(SampleView()));
        var handler = new GetDataTableViewQueryHandler(repository.Object, registry.Object);

        var result = await handler.Handle(new GetDataTableViewQuery("WeatherForecasts", 7, 5), Token);
        result.ShouldSucceed().Id.Should().Be(5);

        repository.Setup(x => x.GetUserViewByIdAsync(7, 6, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableViewDto>.Success(SampleView(id: 6, tableKey: "Other")));
        var mismatch = await handler.Handle(new GetDataTableViewQuery("WeatherForecasts", 7, 6), Token);
        mismatch.ShouldFail().Error.Code.Should().Be("VIEW_NOT_FOUND");

        repository.Setup(x => x.GetUserViewByIdAsync(7, 7, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableViewDto>.Failure(DataTableErrors.ViewNotFound()));
        var missing = await handler.Handle(new GetDataTableViewQuery("WeatherForecasts", 7, 7), Token);
        missing.ShouldFail().Error.Code.Should().Be("VIEW_NOT_FOUND");
    }

    [Fact]
    public async Task GetViewById_ReturnsSharedViewOwnedByAnotherUserAsReadOnly()
    {
        var (repository, registry) = Mocks();
        repository.Setup(x => x.GetUserViewByIdAsync(7, 8, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableViewDto>.Success(
                SampleView(id: 8, isShared: true, isOwner: false)));
        var handler = new GetDataTableViewQueryHandler(repository.Object, registry.Object);

        var result = await handler.Handle(new GetDataTableViewQuery("WeatherForecasts", 7, 8), Token);

        result.ShouldSucceed().Should().BeEquivalentTo(new { Id = 8, IsShared = true, IsOwner = false });
    }

    [Fact]
    public async Task CreateView_ValidPayload_DelegatesWithOwnershipData()
    {
        var (repository, registry) = Mocks(Definition());
        repository.Setup(x => x.CreateUserViewAsync(
                7,
                "WeatherForecasts",
                "My view",
                "desc",
                It.IsAny<DataTableViewConfigurationDto>(),
                false,
                false,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableViewDto>.Success(SampleView()));
        var handler = new CreateDataTableViewCommandHandler(repository.Object, registry.Object);

        var result = await handler.Handle(
            new CreateDataTableViewCommand("WeatherForecasts", 7, SaveRequest()),
            Token);

        result.ShouldSucceed().Id.Should().Be(5);
        repository.Verify(
            x => x.CreateUserViewAsync(
                7,
                "WeatherForecasts",
                "My view",
                "desc",
                It.IsAny<DataTableViewConfigurationDto>(),
                false,
                false,
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task CreateView_SharedPayload_SavesSharedView()
    {
        var (repository, registry) = Mocks(Definition());
        repository.Setup(x => x.CreateUserViewAsync(
                7,
                "WeatherForecasts",
                "My view",
                "desc",
                It.IsAny<DataTableViewConfigurationDto>(),
                false,
                true,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableViewDto>.Success(SampleView(isShared: true)));
        var handler = new CreateDataTableViewCommandHandler(repository.Object, registry.Object);

        var result = await handler.Handle(
            new CreateDataTableViewCommand("WeatherForecasts", 7, SaveRequest(isShared: true)),
            Token);

        result.ShouldSucceed().IsShared.Should().BeTrue("POST must persist isShared=true");
        repository.Verify(
            x => x.CreateUserViewAsync(
                7,
                "WeatherForecasts",
                "My view",
                "desc",
                It.IsAny<DataTableViewConfigurationDto>(),
                false,
                true,
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    private static DataTableViewConfigurationDto InvalidViewConfigurations(string testCase) => testCase switch
    {
        "UnknownSchema" => new DataTableViewConfigurationDto { SchemaVersion = 2 },
        "UnknownDensity" => new DataTableViewConfigurationDto { Density = "dense" },
        "UnknownGroup" => new DataTableViewConfigurationDto { GroupBy = ["Missing"] },
        "GroupSortMismatch" => new DataTableViewConfigurationDto
        {
            GroupBy = ["Summary"],
            Sorting = [new DataTableSortDto { Id = "Date" }]
        },
        "DuplicateGroupCase" => new DataTableViewConfigurationDto { GroupBy = ["Summary", "summary"] },
        "TooManyGroups" => new DataTableViewConfigurationDto { GroupBy = ["Summary", "Date", "TemperatureC", "Fixed"] },
        "PageZero" => new DataTableViewConfigurationDto { PageSize = 0 },
        "PageAboveMax" => new DataTableViewConfigurationDto { PageSize = 101 },
        "NullFilter" => new DataTableViewConfigurationDto { Filters = [null!] },
        "UnknownFilter" => new DataTableViewConfigurationDto { Filters = [new DataTableFilterDto { Id = "Missing", Operator = "equals" }] },
        "UnsupportedOperator" => new DataTableViewConfigurationDto { Filters = [new DataTableFilterDto { Id = "Summary", Operator = "greaterThan", Value = Value("1") }] },
        "BetweenScalar" => new DataTableViewConfigurationDto { Filters = [new DataTableFilterDto { Id = "TemperatureC", Operator = "between", Value = Value("10") }] },
        "NullSort" => new DataTableViewConfigurationDto { Sorting = [null!] },
        "UnknownSort" => new DataTableViewConfigurationDto { Sorting = [new DataTableSortDto { Id = "Missing" }] },
        "UnsortableColumn" => new DataTableViewConfigurationDto { Sorting = [new DataTableSortDto { Id = "Fixed" }] },
        "DuplicateSortCase" => new DataTableViewConfigurationDto { Sorting = [new DataTableSortDto { Id = "Date" }, new DataTableSortDto { Id = "date", Desc = true }] },
        "NullColumn" => new DataTableViewConfigurationDto { Columns = [null!] },
        "UnknownColumn" => new DataTableViewConfigurationDto { Columns = [new DataTableColumnPreferenceDto { Key = "Missing", Order = 1 }] },
        "DuplicateColumnCase" => new DataTableViewConfigurationDto { Columns = [new DataTableColumnPreferenceDto { Key = "Date", Order = 1 }, new DataTableColumnPreferenceDto { Key = "date", Order = 2 }] },
        "DuplicateOrder" => new DataTableViewConfigurationDto { Columns = [new DataTableColumnPreferenceDto { Key = "Date", Order = 1 }, new DataTableColumnPreferenceDto { Key = "Summary", Order = 1 }] },
        "WidthBelowMin" => new DataTableViewConfigurationDto { Columns = [new DataTableColumnPreferenceDto { Key = "Date", Order = 1, Width = 99 }] },
        "WidthAboveMax" => new DataTableViewConfigurationDto { Columns = [new DataTableColumnPreferenceDto { Key = "Date", Order = 1, Width = 201 }] },
        "UnknownPin" => new DataTableViewConfigurationDto { Columns = [new DataTableColumnPreferenceDto { Key = "Date", Order = 1, Pinned = "middle" }] },
        _ => throw new ArgumentOutOfRangeException(nameof(testCase))
    };

    [Theory]
    [InlineData("UnknownSchema")]
    [InlineData("UnknownDensity")]
    [InlineData("UnknownGroup")]
    [InlineData("GroupSortMismatch")]
    [InlineData("DuplicateGroupCase")]
    [InlineData("TooManyGroups")]
    [InlineData("PageZero")]
    [InlineData("PageAboveMax")]
    [InlineData("NullFilter")]
    [InlineData("UnknownFilter")]
    [InlineData("UnsupportedOperator")]
    [InlineData("BetweenScalar")]
    [InlineData("NullSort")]
    [InlineData("UnknownSort")]
    [InlineData("UnsortableColumn")]
    [InlineData("DuplicateSortCase")]
    [InlineData("NullColumn")]
    [InlineData("UnknownColumn")]
    [InlineData("DuplicateColumnCase")]
    [InlineData("DuplicateOrder")]
    [InlineData("WidthBelowMin")]
    [InlineData("WidthAboveMax")]
    [InlineData("UnknownPin")]
    public async Task CreateView_InvalidConfiguration_ReturnsInvalidViewConfigurationWithoutSaving(string testCase)
    {
        var configuration = InvalidViewConfigurations(testCase);
        var (repository, registry) = Mocks(Definition());
        var handler = new CreateDataTableViewCommandHandler(repository.Object, registry.Object);

        var result = await handler.Handle(
            new CreateDataTableViewCommand("WeatherForecasts", 7, SaveRequest(configuration: configuration)),
            Token);

        var error = result.ShouldFail();
        error.Error.Code.Should().Be("INVALID_VIEW_CONFIGURATION");
        error.Error.Type.Should().Be(ErrorType.Validation);
        repository.Verify(
            x => x.CreateUserViewAsync(
                It.IsAny<int>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<DataTableViewConfigurationDto>(),
                It.IsAny<bool>(),
                It.IsAny<bool>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task CreateView_SearchWhenGlobalSearchDisabled_ReturnsInvalidViewConfiguration()
    {
        var (repository, registry) = Mocks(Definition(globalSearch: false));
        var handler = new CreateDataTableViewCommandHandler(repository.Object, registry.Object);

        var result = await handler.Handle(
            new CreateDataTableViewCommand(
                "WeatherForecasts",
                7,
                SaveRequest(configuration: new DataTableViewConfigurationDto { Search = "sun" })),
            Token);

        result.ShouldFail().Error.Code.Should().Be("INVALID_VIEW_CONFIGURATION");
    }

    [Fact]
    public async Task CreateView_GroupByWithGroupSort_IsValid()
    {
        var (repository, registry) = Mocks(Definition());
        repository.Setup(x => x.CreateUserViewAsync(
                7,
                "WeatherForecasts",
                "My view",
                "desc",
                It.IsAny<DataTableViewConfigurationDto>(),
                false,
                false,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableViewDto>.Success(SampleView()));
        var handler = new CreateDataTableViewCommandHandler(repository.Object, registry.Object);

        var result = await handler.Handle(
            new CreateDataTableViewCommand(
                "WeatherForecasts",
                7,
                SaveRequest(configuration: new DataTableViewConfigurationDto
                {
                    GroupBy = ["Summary", "Date"],
                    Sorting = [new DataTableSortDto { Id = "Date", Desc = true }]
                })),
            Token);

        result.ShouldSucceed();
    }

    [Fact]
    public async Task CreateView_MinimalConfiguration_IsValid()
    {
        var (repository, registry) = Mocks(Definition());
        repository.Setup(x => x.CreateUserViewAsync(
                7,
                "WeatherForecasts",
                "My view",
                "desc",
                It.IsAny<DataTableViewConfigurationDto>(),
                false,
                false,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableViewDto>.Success(SampleView(configuration: new DataTableViewConfigurationDto())));
        var handler = new CreateDataTableViewCommandHandler(repository.Object, registry.Object);

        var result = await handler.Handle(
            new CreateDataTableViewCommand(
                "WeatherForecasts",
                7,
                SaveRequest(configuration: new DataTableViewConfigurationDto())),
            Token);

        result.ShouldSucceed();
    }

    [Fact]
    public async Task UpdateView_OwnedView_UpdatesAfterDefinitionCheck()
    {
        var (repository, registry) = Mocks(Definition());
        repository.Setup(x => x.GetUserViewByIdAsync(7, 5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableViewDto>.Success(SampleView()));
        repository.Setup(x => x.UpdateUserViewAsync(
                7,
                5,
                "My view",
                "desc",
                It.IsAny<DataTableViewConfigurationDto>(),
                false,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableViewDto>.Success(SampleView()));
        var handler = new UpdateDataTableViewCommandHandler(repository.Object, registry.Object);

        var result = await handler.Handle(
            new UpdateDataTableViewCommand("WeatherForecasts", 7, 5, SaveRequest()),
            Token);

        result.ShouldSucceed().Id.Should().Be(5);
        repository.Verify(
            x => x.UpdateUserViewAsync(
                7,
                5,
                "My view",
                "desc",
                It.IsAny<DataTableViewConfigurationDto>(),
                false,
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task UpdateView_OwnerTogglesSharing_PersistsIsShared()
    {
        var (repository, registry) = Mocks(Definition());
        repository.Setup(x => x.GetUserViewByIdAsync(7, 5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableViewDto>.Success(SampleView(isShared: true)));
        repository.Setup(x => x.UpdateUserViewAsync(
                7,
                5,
                "My view",
                "desc",
                It.IsAny<DataTableViewConfigurationDto>(),
                true,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableViewDto>.Success(SampleView(isShared: true)));
        var handler = new UpdateDataTableViewCommandHandler(repository.Object, registry.Object);

        var result = await handler.Handle(
            new UpdateDataTableViewCommand("WeatherForecasts", 7, 5, SaveRequest(isShared: true)),
            Token);

        result.ShouldSucceed().IsShared.Should().BeTrue("PUT must persist isShared=true");
        repository.Verify(
            x => x.UpdateUserViewAsync(
                7,
                5,
                "My view",
                "desc",
                It.IsAny<DataTableViewConfigurationDto>(),
                true,
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task MutationHandlers_SharedViewOwnedByAnotherUser_ReturnViewNotFoundWithoutMutation()
    {
        var (repository, registry) = Mocks(Definition());
        repository.Setup(x => x.GetUserViewByIdAsync(7, 8, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableViewDto>.Success(
                SampleView(id: 8, isShared: true, isOwner: false)));

        var update = await new UpdateDataTableViewCommandHandler(repository.Object, registry.Object)
            .Handle(new UpdateDataTableViewCommand("WeatherForecasts", 7, 8, SaveRequest()), Token);
        var delete = await new DeleteDataTableViewCommandHandler(repository.Object, registry.Object)
            .Handle(new DeleteDataTableViewCommand("WeatherForecasts", 7, 8), Token);
        var setDefault = await new SetDefaultDataTableViewCommandHandler(repository.Object, registry.Object)
            .Handle(new SetDefaultDataTableViewCommand("WeatherForecasts", 7, 8), Token);

        update.ShouldFail().Error.Code.Should().Be("VIEW_NOT_FOUND");
        delete.ShouldFail().Error.Code.Should().Be("VIEW_NOT_FOUND");
        setDefault.ShouldFail().Error.Code.Should().Be("VIEW_NOT_FOUND");
        repository.Verify(
            x => x.UpdateUserViewAsync(
                It.IsAny<int>(),
                It.IsAny<int>(),
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<DataTableViewConfigurationDto>(),
                It.IsAny<bool>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
        repository.Verify(x => x.DeleteUserViewAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        repository.Verify(x => x.SetDefaultUserViewAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateView_TableMismatch_ReturnsViewNotFoundWithoutUpdating()
    {
        var (repository, registry) = Mocks(Definition());
        repository.Setup(x => x.GetUserViewByIdAsync(7, 5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableViewDto>.Success(SampleView(tableKey: "Other")));
        var handler = new UpdateDataTableViewCommandHandler(repository.Object, registry.Object);

        var result = await handler.Handle(
            new UpdateDataTableViewCommand("WeatherForecasts", 7, 5, SaveRequest()),
            Token);

        result.ShouldFail().Error.Code.Should().Be("VIEW_NOT_FOUND");
        repository.Verify(
            x => x.UpdateUserViewAsync(
                It.IsAny<int>(),
                It.IsAny<int>(),
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<DataTableViewConfigurationDto>(),
                It.IsAny<bool>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task DeleteView_OwnedView_DeletesAndMismatchRejects()
    {
        var (repository, registry) = Mocks();
        repository.Setup(x => x.GetUserViewByIdAsync(7, 5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableViewDto>.Success(SampleView()));
        repository.Setup(x => x.DeleteUserViewAsync(7, 5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());
        var handler = new DeleteDataTableViewCommandHandler(repository.Object, registry.Object);

        var result = await handler.Handle(new DeleteDataTableViewCommand("WeatherForecasts", 7, 5), Token);
        result.ShouldSucceed();
        repository.Verify(x => x.DeleteUserViewAsync(7, 5, It.IsAny<CancellationToken>()), Times.Once);

        repository.Setup(x => x.GetUserViewByIdAsync(7, 6, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableViewDto>.Success(SampleView(id: 6, tableKey: "Other")));
        var mismatch = await handler.Handle(new DeleteDataTableViewCommand("WeatherForecasts", 7, 6), Token);
        mismatch.ShouldFail().Error.Code.Should().Be("VIEW_NOT_FOUND");
    }

    [Fact]
    public async Task SetDefaultView_OwnedView_ReturnsUpdatedViewAndMismatchRejects()
    {
        var (repository, registry) = Mocks();
        repository.Setup(x => x.GetUserViewByIdAsync(7, 5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableViewDto>.Success(SampleView()));
        repository.Setup(x => x.SetDefaultUserViewAsync(7, 5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableViewDto>.Success(SampleView(isDefault: true)));
        var handler = new SetDefaultDataTableViewCommandHandler(repository.Object, registry.Object);

        var result = await handler.Handle(new SetDefaultDataTableViewCommand("WeatherForecasts", 7, 5), Token);
        result.ShouldSucceed().IsDefault.Should().BeTrue();
        repository.Verify(x => x.SetDefaultUserViewAsync(7, 5, It.IsAny<CancellationToken>()), Times.Once);

        repository.Setup(x => x.GetUserViewByIdAsync(7, 6, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableViewDto>.Success(SampleView(id: 6, tableKey: "Other")));
        var mismatch = await handler.Handle(new SetDefaultDataTableViewCommand("WeatherForecasts", 7, 6), Token);
        mismatch.ShouldFail().Error.Code.Should().Be("VIEW_NOT_FOUND");
        repository.Verify(
            x => x.SetDefaultUserViewAsync(7, 6, It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public void ViewErrors_MapToHttpStatuses()
    {
        ResultStatus.Map(DataTableErrors.ViewNotFound()).Should().Be(404);
        ResultStatus.Map(DataTableErrors.ViewNameConflict()).Should().Be(409);
        ResultStatus.Map(DataTableErrors.InvalidViewConfiguration()).Should().Be(400);
        DataTableErrors.ViewNameConflict().Type.Should().Be(ErrorType.Conflict);
        DataTableErrors.ViewNotFound().Type.Should().Be(ErrorType.NotFound);
    }

    [Fact]
    public void ViewDto_SerializesContractShape()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(SampleView(), options));
        var root = document.RootElement;

        root.GetProperty("id").GetInt32().Should().Be(5);
        root.GetProperty("tableKey").GetString().Should().Be("WeatherForecasts");
        root.GetProperty("name").GetString().Should().Be("My view");
        root.GetProperty("isDefault").GetBoolean().Should().BeFalse();
        root.GetProperty("isShared").GetBoolean().Should().BeFalse();
        root.GetProperty("isOwner").GetBoolean().Should().BeTrue();
        var configuration = root.GetProperty("configuration");
        configuration.GetProperty("schemaVersion").GetInt32().Should().Be(1);
        configuration.GetProperty("search").GetString().Should().Be("sun");
        configuration.GetProperty("density").GetString().Should().Be("compact");
        configuration.GetProperty("pageSize").GetInt32().Should().Be(25);
        configuration.GetProperty("filters")[0].GetProperty("id").GetString().Should().Be("Summary");
        configuration.GetProperty("sorting")[0].GetProperty("id").GetString().Should().Be("Date");
        configuration.GetProperty("columns")[0].GetProperty("key").GetString().Should().Be("Date");
        document.RootElement.ToString().Should().NotContainEquivalentOf("filterOptionsSource");
    }

    [Fact]
    public void ViewDto_NestedFilterGroupRoundTripsWithoutChangingTheLegacyShape()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var original = JsonSerializer.Deserialize<DataTableViewConfigurationDto>(
            """{"filterGroup":{"operator":"and","groups":[{"operator":"or","filters":[{"id":"Summary","operator":"equals","value":"rain"}]}]}}""",
            options);
        var view = JsonSerializer.SerializeToElement(SampleView(configuration: original), options);

        var group = view.GetProperty("configuration").GetProperty("filterGroup");
        group.GetProperty("operator").GetString().Should().Be("and");
        group.GetProperty("groups")[0].GetProperty("operator").GetString().Should().Be("or");
        JsonSerializer.SerializeToElement(SampleView(), options)
            .GetProperty("configuration").TryGetProperty("filterGroup", out _).Should().BeFalse();
    }

    [Fact]
    public async Task RepositoryViewFailures_ReturnModuleCodes()
    {
        var getRepository = new DataTableRepository(new ThrowingConnectionFactory(), new RecordingLogger<DataTableRepository>());
        var getResult = await getRepository.GetUserViewsAsync(7, "WeatherForecasts", Token);
        getResult.ShouldFail().Code.Should().Be("CONFIG_ERROR");

        var createRepository = new DataTableRepository(new ThrowingConnectionFactory(), new RecordingLogger<DataTableRepository>());
        var createResult = await createRepository.CreateUserViewAsync(
            7,
            "WeatherForecasts",
            "v",
            null,
            ValidConfiguration(),
            false,
            false,
            Token);
        createResult.ShouldFail().Code.Should().Be("SAVE_CONFIG_ERROR");

        var deleteRepository = new DataTableRepository(new ThrowingConnectionFactory(), new RecordingLogger<DataTableRepository>());
        var deleteResult = await deleteRepository.DeleteUserViewAsync(7, 5, Token);
        deleteResult.ShouldFail().Code.Should().Be("RESET_CONFIG_ERROR");
    }
    [Theory]
    [InlineData("comfortable", "left", 1, 100)]
    [InlineData("compact", "right", 100, 200)]
    [InlineData("spacious", "RIGHT", 20, 140)]
    public async Task CreateView_AcceptsDocumentedDensitiesPinsBoundsAndNestedFilters(
        string density, string pin, int pageSize, int width)
    {
        var definition = Definition();
        var configuration = new DataTableViewConfigurationDto
        {
            Density = density,
            PageSize = pageSize,
            Columns = [new() { Key = "date", Order = 1, Width = width, Pinned = pin }],
            Sorting = [new() { Id = "DATE", Desc = true }],
            FilterGroup = new() { Operator = "and", Groups = [
                new() { Operator = "or", Filters = [new() { Id = "summary", Operator = "contains", Value = Value("\"sun\"") }] }
            ] }
        };
        var view = SampleView(configuration: configuration);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var token = cts.Token;
        var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var registry = new Mock<IGridDataProviderRegistry>(MockBehavior.Strict);
        registry.Setup(x => x.IsRegistered("WeatherForecasts")).Returns(true);
        repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", token))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Success(definition));
        repository.Setup(x => x.CreateUserViewAsync(7, "WeatherForecasts", "My view", "desc", configuration, false, false, token))
            .ReturnsAsync(Result<DataTableViewDto>.Success(view));

        var handler = new CreateDataTableViewCommandHandler(repository.Object, registry.Object);
        (await handler.Handle(new("WeatherForecasts", 7, SaveRequest(configuration: configuration)), token))
            .ShouldSucceed().Should().BeSameAs(view);
        repository.Verify(x => x.GetDefinitionAsync("WeatherForecasts", token), Times.Once);
        repository.Verify(x => x.CreateUserViewAsync(7, "WeatherForecasts", "My view", "desc", configuration, false, false, token), Times.Once);
        registry.Verify(x => x.IsRegistered("WeatherForecasts"), Times.Once);
        repository.VerifyNoOtherCalls();
        registry.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateView_RejectsZeroUnboundedWidthOrInvalidNestedFilterWithoutSaving(bool nestedFilter)
    {
        var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var registry = new Mock<IGridDataProviderRegistry>(MockBehavior.Strict);
        registry.Setup(x => x.IsRegistered("WeatherForecasts")).Returns(true);
        repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", Token))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Success(Definition()));
        var configuration = nestedFilter
            ? new DataTableViewConfigurationDto
            {
                FilterGroup = new() { Operator = "and", Filters = [new() { Id = "Missing", Operator = "equals", Value = Value("\"sun\"") }] }
            }
            : new DataTableViewConfigurationDto { Columns = [new() { Key = "TemperatureC", Order = 1, Width = 0 }] };
        var handler = new CreateDataTableViewCommandHandler(repository.Object, registry.Object);
        (await handler.Handle(new("WeatherForecasts", 7, SaveRequest(configuration: configuration)), Token))
            .ShouldFail().Error.Code.Should().Be("INVALID_VIEW_CONFIGURATION");
        repository.Verify(x => x.GetDefinitionAsync("WeatherForecasts", Token), Times.Once);
        registry.Verify(x => x.IsRegistered("WeatherForecasts"), Times.Once);
        repository.VerifyNoOtherCalls();
        registry.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ViewByIdDeleteAndDefault_RejectUnregisteredTableBeforeLoadingOwnership()
    {
        var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var registry = new Mock<IGridDataProviderRegistry>(MockBehavior.Strict);
        registry.Setup(x => x.IsRegistered("Users")).Returns(false);
        var r = repository.Object;
        var p = registry.Object;
        (await new GetDataTableViewQueryHandler(r, p).Handle(new("Users", 7, 5), Token))
            .ShouldFail().Error.Code.Should().Be("TABLE_NOT_FOUND");
        (await new DeleteDataTableViewCommandHandler(r, p).Handle(new("Users", 7, 5), Token))
            .ShouldFail().Error.Code.Should().Be("TABLE_NOT_FOUND");
        (await new SetDefaultDataTableViewCommandHandler(r, p).Handle(new("Users", 7, 5), Token))
            .ShouldFail().Error.Code.Should().Be("TABLE_NOT_FOUND");
        registry.Verify(x => x.IsRegistered("Users"), Times.Exactly(3));
        registry.VerifyNoOtherCalls();
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CreateAndUpdateView_RejectEmptyDefinitionEvenWhenAllConfigurationIsInherited()
    {
        var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var registry = new Mock<IGridDataProviderRegistry>(MockBehavior.Strict);
        registry.Setup(x => x.IsRegistered("WeatherForecasts")).Returns(true);
        repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", Token))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Success(Definition() with { Columns = [] }));
        repository.Setup(x => x.GetUserViewByIdAsync(7, 5, Token))
            .ReturnsAsync(Result<DataTableViewDto>.Success(SampleView()));
        var request = SaveRequest(configuration: new());
        (await new CreateDataTableViewCommandHandler(repository.Object, registry.Object)
            .Handle(new("WeatherForecasts", 7, request), Token)).ShouldFail().Error.Code.Should().Be("TABLE_NOT_FOUND");
        (await new UpdateDataTableViewCommandHandler(repository.Object, registry.Object)
            .Handle(new("WeatherForecasts", 7, 5, request), Token)).ShouldFail().Error.Code.Should().Be("TABLE_NOT_FOUND");
        repository.Verify(x => x.GetDefinitionAsync("WeatherForecasts", Token), Times.Exactly(2));
        repository.Verify(x => x.GetUserViewByIdAsync(7, 5, Token), Times.Once);
        registry.Verify(x => x.IsRegistered("WeatherForecasts"), Times.Exactly(2));
        repository.VerifyNoOtherCalls();
        registry.VerifyNoOtherCalls();
    }

}
