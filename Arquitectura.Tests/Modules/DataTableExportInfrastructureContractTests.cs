using System.Data;
using System.Linq.Expressions;
using System.Text.Json;
using Arquitectura.Tests.Persistence;
using BuildingBlocks.Abstractions.Jobs;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Infrastructure.DependencyInjection;
using Modules.DataTable.Infrastructure.Persistence.Providers;
using Modules.DataTable.Infrastructure.Persistence.Scoped;
using Modules.DataTable.Providers;
using Modules.DataTable.Scoped;
using Modules.DataTable.Jobs;
using ResulTus.Contracts;
using Modules.DataTable.Infrastructure.Jobs;
using Modules.DataTable.Infrastructure.Persistence;
using Modules.DataTable.Persistence;
using Moq;
using ResulTus.Testing;
using Xunit;
using static Arquitectura.Tests.Persistence.LabRequestGridRepositoryTests;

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

    [Fact]
    public void Composition_RegistersAllContractsAndPreservesConfiguredClockAndOptions()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2040, 2, 29, 0, 0, 0, TimeSpan.Zero));
        var settings = new Dictionary<string, string?> { ["ConnectionStrings:DefaultConnection"] = "fixture", ["DataTable:Export:OutputDirectory"] = "fixture-exports" };
        var services = new ServiceCollection().AddSingleton<TimeProvider>(clock);
        services.AddDataTableModule(new ConfigurationBuilder().AddInMemoryCollection(settings).Build()).Should().BeSameAs(services);
        Type[] contracts =
        [
            typeof(IContractValidator<GetDataTableGridDataQuery>), typeof(IContractValidator<CreateDataTableExportCommand>),
            typeof(IContractValidator<GetDataTableDefinitionQuery>), typeof(IContractValidator<GetDataTablePreferencesQuery>),
            typeof(IContractValidator<DeleteDataTablePreferencesCommand>), typeof(IContractValidator<SaveDataTablePreferencesCommand>),
            typeof(IContractValidator<GetDataTableViewsQuery>), typeof(IContractValidator<GetDataTableViewQuery>),
            typeof(IContractValidator<CreateDataTableViewCommand>), typeof(IContractValidator<UpdateDataTableViewCommand>),
            typeof(IContractValidator<DeleteDataTableViewCommand>), typeof(IContractValidator<GetDataTableExportStatusQuery>),
            typeof(IContractValidator<GetDataTableExportDownloadQuery>), typeof(IContractValidator<SetDefaultDataTableViewCommand>)
        ];
        foreach (var contract in contracts)
            services.Should().Contain(d => d.ServiceType == contract && d.Lifetime == ServiceLifetime.Singleton);
        (Type Service, Type? Implementation)[] scoped =
        [
            (typeof(IGridDataProvider), typeof(WeatherForecastGridDataProvider)), (typeof(IGridDataProviderRegistry), typeof(GridDataProviderRegistry)),
            (typeof(IDataTableRepository), typeof(DataTableRepository)), (typeof(ILabRequestGridRepository), typeof(LabRequestGridRepository)),
            (typeof(ILabRequestGridProvider), typeof(LabRequestGridDataProvider)), (typeof(LabRequestGridService), typeof(LabRequestGridService)),
            (typeof(ExportFileStorage), typeof(ExportFileStorage)), (typeof(IExportFileStorage), null),
            (typeof(IExportJobQueue), typeof(BackgroundJobExportJobQueue)), (typeof(DataTableExportJob), typeof(DataTableExportJob))
        ];
        foreach (var (service, implementation) in scoped)
            services.Should().Contain(d => d.ServiceType == service && d.Lifetime == ServiceLifetime.Scoped
                && (implementation is null ? d.ImplementationFactory != null : d.ImplementationType == implementation));
        services.Should().Contain(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(ExportRecoveryService));
        using var provider = services.BuildServiceProvider();
        provider.GetServices<TimeProvider>().Should().ContainSingle().Which.Should().BeSameAs(clock);
        provider.GetRequiredService<IOptions<DataTableExportOptions>>().Value.OutputDirectory.Should().Be("fixture-exports");

        foreach (var absent in new string?[] { null, "", " " })
        {
            var defaults = new ServiceCollection();
            defaults.AddDataTableModule(new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?> { ["ConnectionStrings:DefaultConnection"] = absent }).Build());
            defaults.Should().NotContain(d => d.ServiceType == typeof(IHostedService));
            using var defaultProvider = defaults.BuildServiceProvider();
            defaultProvider.GetRequiredService<TimeProvider>().Should().BeSameAs(TimeProvider.System);
            defaultProvider.GetRequiredService<IOptions<DataTableExportOptions>>().Value.OutputDirectory
                .Should().Be(Path.Combine(Path.GetTempPath(), "arquitectura-exports"));
        }
    }

    [Fact]
    public async Task GlobalDefinitions_MapApprovedColumnsAndRejectMissingDefinition()
    {
        var summary = Table([("TableKey", typeof(string)), ("Title", typeof(string)), ("Description", typeof(string)), ("DefinitionVersion", typeof(int))],
            ["WeatherForecasts", "Weather", "Synthetic", 3]);
        var definition = Definition();
        definition.Rows[0]["TableKey"] = "WeatherForecasts";
        definition.Rows[0]["Title"] = "Weather";
        definition.Rows[0]["DefinitionVersion"] = 3;
        var columns = Columns("Id", "Summary", "Private");
        columns.Rows[0]["DataType"] = "integer";
        columns.Rows[0]["AllowedOperatorsJson"] = DBNull.Value;
        columns.Rows[1]["AllowedOperatorsJson"] = "[\"contains\"]";
        columns.Rows[1]["MetadataJson"] = "{\"badge\":true}";
        using var fixture = new Fixture([summary], [definition, columns], [definition.Clone()]);
        var list = (await fixture.GlobalRepo.GetDefinitionsAsync(Token)).ShouldSucceed();
        list.Single().Should().Be(new DataTableDefinitionSummaryDto("WeatherForecasts", "Weather", "Synthetic", 3));
        var item = (await fixture.GlobalRepo.GetDefinitionAsync("WeatherForecasts", Token)).ShouldSucceed();
        item.TableKey.Should().Be("WeatherForecasts");
        item.DefinitionVersion.Should().Be(3);
        item.Columns.Select(x => x.Key).Should().Equal("Id", "Summary");
        item.Columns[1].AllowedOperators.Should().Equal("contains");
        item.Columns[1].Metadata!.Value.GetProperty("badge").GetBoolean().Should().BeTrue();
        item.Columns[0].Metadata.Should().BeNull();
        (await fixture.GlobalRepo.GetDefinitionAsync("Missing", Token)).ShouldFail().Code.Should().Be("TABLE_NOT_FOUND");
        AssertCommands(fixture, "sp_GetTableDefinitions", "sp_GetTableDefinition", "sp_GetTableDefinition");
        fixture.Commands[1].Parameters["TableKey"].Value.Should().Be("WeatherForecasts");
        fixture.Commands[2].Parameters["TableKey"].Value.Should().Be("Missing");
    }

    [Fact]
    public async Task GlobalPreferences_ReadMissingBlankAndStoredDocuments()
    {
        var blank = EmptyPreference();
        blank.Rows.Add(" ", 1, 2, new DateTime(2040, 2, 29, 0, 0, 0, DateTimeKind.Utc));
        var stored = EmptyPreference();
        stored.Rows.Add("{\"pageSize\":50,\"density\":\"compact\"}", 1, 4, new DateTime(2040, 2, 29, 0, 0, 0, DateTimeKind.Utc));
        using var fixture = new Fixture([EmptyPreference()], [blank], [stored]);
        var absent = (await fixture.GlobalRepo.GetUserPreferencesAsync(7, "WeatherForecasts", Token)).ShouldSucceed();
        absent.Revision.Should().Be(0);
        absent.Preferences.Should().BeNull();
        var legacy = (await fixture.GlobalRepo.GetUserPreferencesAsync(7, "WeatherForecasts", Token)).ShouldSucceed();
        legacy.Revision.Should().Be(2);
        legacy.Preferences.Should().BeNull();
        var document = (await fixture.GlobalRepo.GetUserPreferencesAsync(7, "WeatherForecasts", Token)).ShouldSucceed();
        document.Revision.Should().Be(4);
        document.Preferences!.PageSize.Should().Be(50);
        document.Preferences.Density.Should().Be("compact");
        AssertCommands(fixture, "sp_GetUserTablePreferences", "sp_GetUserTablePreferences", "sp_GetUserTablePreferences");
        foreach (var command in fixture.Commands)
        {
            command.Parameters["UserId"].Value.Should().Be(7);
            command.Parameters["TableKey"].Value.Should().Be("WeatherForecasts");
        }
    }

    [Fact]
    public async Task GlobalPreferences_SaveConflictAndResetKeepExpectedRevisionAndPayload()
    {
        DataTable Outcome(string result, int? revision) => Table([("Outcome", typeof(string)), ("Revision", typeof(int)), ("UpdatedAt", typeof(DateTime))],
            [result, (object?)revision ?? DBNull.Value, new DateTime(2040, 2, 29, 0, 0, 0, DateTimeKind.Utc)]);
        using var fixture = new Fixture([Outcome("SAVED", 2)], [Outcome("CONFLICT", 7)], [Outcome("UNKNOWN", null)]);
        var prefs = new DataTablePreferencesDto { PageSize = 50, Density = "compact" };
        var saved = (await fixture.GlobalRepo.SaveUserPreferencesAsync(7, "WeatherForecasts", 1, 1, prefs, Token)).ShouldSucceed();
        saved.Revision.Should().Be(2);
        saved.Preferences.Should().BeSameAs(prefs);
        (await fixture.GlobalRepo.SaveUserPreferencesAsync(7, "WeatherForecasts", 1, 1, prefs, Token)).ShouldFail().Message
            .Should().Be(DataTableErrors.PreferencesConflict(7).Message);
        (await fixture.GlobalRepo.SaveUserPreferencesAsync(7, "WeatherForecasts", 1, 1, prefs, Token)).ShouldFail().Code.Should().Be("SAVE_CONFIG_ERROR");
        (await fixture.GlobalRepo.DeleteUserPreferencesAsync(7, "WeatherForecasts", Token)).ShouldSucceed();
        AssertCommands(fixture, "sp_SaveUserTablePreferences", "sp_SaveUserTablePreferences", "sp_SaveUserTablePreferences", "sp_DeleteUserTablePreferences");
        var command = fixture.Commands[0];
        command.Parameters["ExpectedRevision"].Value.Should().Be(1);
        using var document = JsonDocument.Parse((string)command.Parameters["PreferencesJson"].Value!);
        document.RootElement.GetProperty("pageSize").GetInt32().Should().Be(50);
        fixture.Commands[3].Parameters["UserId"].Value.Should().Be(7);
    }

    [Fact]
    public async Task GlobalViews_MapSharedOwnerFlagsAndLegacyConfigurations()
    {
        var shared = View(shared: true, owner: false, table: "WeatherForecasts", json: " ");
        var stored = View(table: "WeatherForecasts", json: "{\"schemaVersion\":1,\"search\":\"Rain\"}");
        var legacy = View(table: "WeatherForecasts", json: "null");
        using var fixture = new Fixture([shared], [stored], [legacy], [stored.Clone()]);
        var all = (await fixture.GlobalRepo.GetUserViewsAsync(7, "WeatherForecasts", Token)).ShouldSucceed();
        all.Single().IsShared.Should().BeTrue();
        all.Single().IsOwner.Should().BeFalse();
        all.Single().Configuration.SchemaVersion.Should().Be(1);
        (await fixture.GlobalRepo.GetUserViewByIdAsync(7, 1, Token)).ShouldSucceed().Configuration.Search.Should().Be("Rain");
        (await fixture.GlobalRepo.GetUserViewByIdAsync(7, 1, Token)).ShouldSucceed().Configuration.SchemaVersion.Should().Be(1);
        (await fixture.GlobalRepo.GetUserViewByIdAsync(7, 1, Token)).ShouldFail().Code.Should().Be("VIEW_NOT_FOUND");
        AssertCommands(fixture, "sp_GetUserTableViews", "sp_GetUserTableViewById", "sp_GetUserTableViewById", "sp_GetUserTableViewById");
    }

    [Fact]
    public async Task GlobalViews_MutationsReadBackAndMapConflictsAndNotFound()
    {
        DataTable Outcome(string name, int? id = 1) => Table([("Outcome", typeof(string)), ("Id", typeof(int))], [name, (object?)id ?? DBNull.Value]);
        DataTable SavedView() => View(table: "WeatherForecasts", json: "{\"schemaVersion\":1,\"search\":\"Rain\"}");
        using var fixture = new Fixture([Outcome("SAVED")], [SavedView()], [Outcome("NAME_CONFLICT")], [Outcome("SAVED", 0)], [Outcome("UNKNOWN")],
            [Outcome("SAVED")], [SavedView()], [Outcome("NAME_CONFLICT")], [Outcome("NOT_FOUND")], [Outcome("UNKNOWN")],
            [Outcome("SAVED")], [SavedView()], [Outcome("NOT_FOUND")], [Table([("Deleted", typeof(int))], [1])], [Table([("Deleted", typeof(int))], [0])]);
        var config = new DataTableViewConfigurationDto { Search = "Rain" };
        (await fixture.GlobalRepo.CreateUserViewAsync(7, "WeatherForecasts", "Fixture", null, config, true, false, Token)).ShouldSucceed().Id.Should().Be(1);
        (await fixture.GlobalRepo.CreateUserViewAsync(7, "WeatherForecasts", "Fixture", null, config, true, false, Token)).ShouldFail().Code.Should().Be("VIEW_NAME_CONFLICT");
        (await fixture.GlobalRepo.CreateUserViewAsync(7, "WeatherForecasts", "Fixture", null, config, true, false, Token)).ShouldFail().Code.Should().Be("SAVE_CONFIG_ERROR");
        (await fixture.GlobalRepo.CreateUserViewAsync(7, "WeatherForecasts", "Fixture", null, config, true, false, Token)).ShouldFail().Code.Should().Be("SAVE_CONFIG_ERROR");
        (await fixture.GlobalRepo.UpdateUserViewAsync(7, 1, "Fixture", null, config, true, Token)).ShouldSucceed().Id.Should().Be(1);
        (await fixture.GlobalRepo.UpdateUserViewAsync(7, 1, "Fixture", null, config, true, Token)).ShouldFail().Code.Should().Be("VIEW_NAME_CONFLICT");
        (await fixture.GlobalRepo.UpdateUserViewAsync(7, 1, "Fixture", null, config, true, Token)).ShouldFail().Code.Should().Be("VIEW_NOT_FOUND");
        (await fixture.GlobalRepo.UpdateUserViewAsync(7, 1, "Fixture", null, config, true, Token)).ShouldFail().Code.Should().Be("SAVE_CONFIG_ERROR");
        (await fixture.GlobalRepo.SetDefaultUserViewAsync(7, 1, Token)).ShouldSucceed().Id.Should().Be(1);
        (await fixture.GlobalRepo.SetDefaultUserViewAsync(7, 1, Token)).ShouldFail().Code.Should().Be("VIEW_NOT_FOUND");
        (await fixture.GlobalRepo.DeleteUserViewAsync(7, 1, Token)).ShouldSucceed();
        (await fixture.GlobalRepo.DeleteUserViewAsync(7, 1, Token)).ShouldFail().Code.Should().Be("VIEW_NOT_FOUND");
        AssertCommands(fixture, "sp_CreateUserTableView", "sp_GetUserTableViewById", "sp_CreateUserTableView", "sp_CreateUserTableView",
            "sp_CreateUserTableView", "sp_UpdateUserTableView", "sp_GetUserTableViewById", "sp_UpdateUserTableView", "sp_UpdateUserTableView",
            "sp_UpdateUserTableView", "sp_SetDefaultUserTableView", "sp_GetUserTableViewById", "sp_SetDefaultUserTableView",
            "sp_DeleteUserTableView", "sp_DeleteUserTableView");
        using var json = JsonDocument.Parse((string)fixture.Commands[0].Parameters["ConfigurationJson"].Value!);
        json.RootElement.GetProperty("search").GetString().Should().Be("Rain");
    }

    [Fact]
    public async Task GlobalExport_CreateAndLookupPreservePayloadAndExcludeScopedFields()
    {
        var id = Guid.NewGuid();
        var row = Export();
        row.Rows[0]["RequestId"] = id;
        row.Rows[0]["TableKey"] = "WeatherForecasts";
        row.Rows[0]["FiltersJson"] = "[{\"id\":\"Summary\"}]";
        row.Rows[0]["SortingJson"] = "[{\"id\":\"Id\"}]";
        var legacy = Export();
        legacy.Rows[0]["RequestId"] = id;
        legacy.Rows[0]["TableKey"] = "WeatherForecasts";
        legacy.Rows[0]["FiltersJson"] = DBNull.Value;
        legacy.Rows[0]["SortingJson"] = DBNull.Value;
        using var fixture = new Fixture([Table([("Outcome", typeof(string))], ["CREATED"])], [Table([("Outcome", typeof(string))], ["QUOTA"])],
            [row], [legacy], [EmptyExport()]);
        var payload = new ExportRequestPayload("[]", "Rain", "[]", 1, 20, true, null, null);
        var created = (await fixture.GlobalRepo.CreateExportRequestAsync(7, "WeatherForecasts", payload, Token)).ShouldSucceed();
        created.RequestId.Should().NotBeEmpty();
        created.Message.Should().NotBeNullOrWhiteSpace();
        fixture.Commands[0].Parameters["RequestId"].Value.Should().Be(created.RequestId);
        fixture.Commands[0].Parameters["Search"].Value.Should().Be("Rain");
        (await fixture.GlobalRepo.CreateExportRequestAsync(7, "WeatherForecasts", payload, Token)).ShouldFail().Code.Should().Be("EXPORT_QUOTA_EXCEEDED");
        var record = (await fixture.GlobalRepo.GetExportRequestAsync(7, id, Token)).ShouldSucceed();
        record.RequestId.Should().Be(id);
        record.FiltersJson.Should().Be("[{\"id\":\"Summary\"}]");
        record.SortingJson.Should().Be("[{\"id\":\"Id\"}]");
        record.OrganizationId.Should().BeNull();
        record.AccessMask.Should().Be(0);
        record.ActorUserId.Should().BeNull();
        var legacyRecord = (await fixture.GlobalRepo.GetExportRequestAsync(7, id, Token)).ShouldSucceed();
        legacyRecord.FiltersJson.Should().Be("[]");
        legacyRecord.SortingJson.Should().Be("[]");
        (await fixture.GlobalRepo.GetExportRequestAsync(7, id, Token)).ShouldFail().Code.Should().Be("EXPORT_NOT_FOUND");
        AssertCommands(fixture, "sp_CreateExportRequest", "sp_CreateExportRequest", "sp_GetExportRequest", "sp_GetExportRequest", "sp_GetExportRequest");
    }

    [Fact]
    public async Task GlobalExport_DispatchClaimAndCompletionPreserveExecutionFence()
    {
        DataTable Outcome(int value) => Table([("Outcome", typeof(int))], [value]);
        var id = Guid.NewGuid();
        var execution = Guid.NewGuid();
        using var fixture = new Fixture([Table([("RequestId", typeof(Guid)), ("UserId", typeof(int))], [id, 7])],
            [Outcome(1)], [Outcome(0)], [Outcome(1)], [Outcome(2)], [Outcome(0)]);
        (await fixture.GlobalRepo.GetExportDispatchBatchAsync(Token)).ShouldSucceed().Single().Should().Be(new ExportDispatch(id, 7));
        (await fixture.GlobalRepo.ClaimExportRequestAsync(7, id, execution, Token)).ShouldSucceed().Should().BeTrue();
        (await fixture.GlobalRepo.ClaimExportRequestAsync(7, id, execution, Token)).ShouldSucceed().Should().BeFalse();
        (await fixture.GlobalRepo.CompleteExportRequestAsync(id, execution, "Completed", "fixture.csv", "fixture.csv", null, Token)).ShouldSucceed();
        (await fixture.GlobalRepo.CompleteExportRequestAsync(id, execution, "Completed", "fixture.csv", "fixture.csv", null, Token)).ShouldFail().Code.Should().Be("ORGANIZATION_FORBIDDEN");
        (await fixture.GlobalRepo.CompleteExportRequestAsync(id, execution, "Failed", null, null, "Safe fixture", Token)).ShouldFail().Code.Should().Be("EXPORT_ERROR");
        AssertCommands(fixture, "sp_GetExportDispatchBatch", "sp_ClaimExportRequest", "sp_ClaimExportRequest",
            "sp_CompleteExportRequest", "sp_CompleteExportRequest", "sp_CompleteExportRequest");
        foreach (var command in fixture.Commands.Skip(1))
        {
            command.Parameters["RequestId"].Value.Should().Be(id);
            command.Parameters["ExecutionId"].Value.Should().Be(execution);
        }
        fixture.Commands[^1].Parameters["Status"].Value.Should().Be("Failed");
    }

    private static void AssertCommands(Fixture fixture, params string[] procedures)
    {
        fixture.Commands.Select(x => x.CommandText).Should().Equal(procedures);
        fixture.Commands.Should().OnlyContain(x => x.CommandType == CommandType.StoredProcedure);
        fixture.OpenTokens.Should().HaveCount(procedures.Length).And.OnlyContain(x => x == Token);
    }

}
