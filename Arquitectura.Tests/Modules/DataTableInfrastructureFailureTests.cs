using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using Arquitectura.Tests.Persistence;
using BuildingBlocks.Abstractions.Pagination;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Infrastructure.Jobs;
using Modules.DataTable.Infrastructure.Persistence;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using Modules.DataTable.Scoped;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class DataTableInfrastructureFailureTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RepositoryTechnicalFailures_PreserveOperationCodesAndDoNotLeakServerText()
    {
        var logger = new RecordingLogger<DataTableRepository>();
        var repository = new DataTableRepository(new ThrowingConnectionFactory(), logger);
        var id = Guid.NewGuid();
        var failures = new[]
        {
            ((await repository.GetUserViewByIdAsync(7, 5, Token)).ShouldFail().Error, "CONFIG_ERROR"),
            ((await repository.UpdateUserViewAsync(7, 5, "fixture", null, new(), false, Token)).ShouldFail().Error, "SAVE_CONFIG_ERROR"),
            ((await repository.SetDefaultUserViewAsync(7, 5, Token)).ShouldFail().Error, "RESET_CONFIG_ERROR"),
            ((await repository.DeleteUserPreferencesAsync(7, "WeatherForecasts", Token)).ShouldFail().Error, "RESET_CONFIG_ERROR"),
            ((await repository.ClaimExportRequestAsync(7, id, Guid.NewGuid(), Token)).ShouldFail().Error, "EXPORT_ERROR"),
            ((await repository.GetExportDispatchBatchAsync(Token)).ShouldFail().Error, "EXPORT_ERROR"),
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
    public async Task StorageCreationReadAndPublicationFailures_DoNotPublishOrDeleteOtherFiles()
    {
        var directory = Directory.CreateTempSubdirectory("qa484-");
        try
        {
            var logger = new RecordingLogger<ExportFileStorage>();
            var blockedRoot = Path.Combine(directory.FullName, "root-is-file");
            await File.WriteAllTextAsync(blockedRoot, "retained", Token);
            var blocked = new ExportFileStorage(Options.Create(new DataTableExportOptions { OutputDirectory = blockedRoot }),
                logger, TimeProvider.System);
            (await blocked.OpenWriteAsync("export.csv", Token)).ShouldFail().Code.Should().Be("EXPORT_FAILED");
            (await File.ReadAllTextAsync(blockedRoot, Token)).Should().Be("retained");

            var storage = new ExportFileStorage(Options.Create(new DataTableExportOptions { OutputDirectory = directory.FullName }),
                logger, TimeProvider.System);
            var lockedPath = Path.Combine(directory.FullName, "locked.csv");
            await File.WriteAllTextAsync(lockedPath, "unchanged", Token);
            await using (var locked = new FileStream(lockedPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                (await storage.OpenReadAsync(lockedPath, "locked.csv", Token)).ShouldFail().Code.Should().Be("EXPORT_NOT_FOUND");
            }
            (await File.ReadAllTextAsync(lockedPath, Token)).Should().Be("unchanged");

            var destination = Path.Combine(directory.FullName, "colliding.csv");
            Directory.CreateDirectory(destination);
            var sentinel = Path.Combine(destination, "retained.txt");
            await File.WriteAllTextAsync(sentinel, "retained", Token);
            await using (var writer = (await storage.OpenWriteAsync("colliding.csv", Token)).ShouldSucceed())
            {
                await writer.Content.WriteAsync("payload"u8.ToArray(), Token);
                (await writer.CompleteAsync(Token)).ShouldFail().Code.Should().Be("EXPORT_FAILED");
            }
            File.Exists(destination).Should().BeFalse();
            (await File.ReadAllTextAsync(sentinel, Token)).Should().Be("retained");
            Directory.GetFiles(directory.FullName, "*.part", SearchOption.AllDirectories).Should().BeEmpty();
            logger.Entries.Should().HaveCount(3).And.OnlyContain(e => e.Level == LogLevel.Warning && e.Exception != null);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task ScopedStorage_DirectoryCollisionCannotBeOpenedOrDiscardedAsAnExport()
    {
        var directory = Directory.CreateTempSubdirectory("qa484-");
        try
        {
            var storage = new ExportFileStorage(Options.Create(new DataTableExportOptions { OutputDirectory = directory.FullName }),
                new RecordingLogger<ExportFileStorage>(), TimeProvider.System);
            var name = $"{LabRequestGridPolicy.TableKey}-{Guid.NewGuid():N}.csv";
            // Real storage creates the private scope with its required permissions.
            await using (var writer = (await storage.OpenWriteAsync(name, Token)).ShouldSucceed()) { }
            var collision = Directory.CreateDirectory(Path.Combine(directory.FullName, "scoped", name));
            var sentinel = Path.Combine(collision.FullName, "retained.txt");
            await File.WriteAllTextAsync(sentinel, "retained", Token);
            (await storage.OpenScopedReadAsync(name, Token)).ShouldFail().Code.Should().Be("EXPORT_NOT_FOUND");
            (await storage.DiscardScopedPublishedAsync(name, Token)).ShouldFail().Code.Should().Be("EXPORT_ERROR");
            (await File.ReadAllTextAsync(sentinel, Token)).Should().Be("retained");
            collision.Delete(recursive: true);
            (await storage.DiscardScopedPublishedAsync(name, Token)).IsSuccess.Should().BeTrue();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task ExportJob_UnexpectedProviderFault_PersistsSafeFailureAndRemovesPartialFile()
    {
        var requestId = Guid.NewGuid();
        var directory = Directory.CreateTempSubdirectory("qa484-");
        try
        {
            var (repository, registry, _) = DataTableExportTests.ExportMocks();
            repository.Setup(x => x.GetExportRequestAsync(7, requestId, Token))
                .ReturnsAsync(Result<ExportRequestRecord>.Success(DataTableExportTests.Record(requestId)));
            repository.Setup(x => x.ClaimExportRequestAsync(7, requestId, It.IsAny<Guid>(), Token))
                .ReturnsAsync(Result<bool>.Success(true));
            repository.Setup(x => x.CompleteExportRequestAsync(requestId, It.IsAny<Guid>(), "Failed", null, null,
                DataTableErrors.ExportFailed().Message, It.Is<CancellationToken>(t => !t.IsCancellationRequested)))
                .ReturnsAsync(Result.Success());
            var provider = new Mock<IGridDataProvider>(MockBehavior.Strict);
            provider.Setup(x => x.ExecuteAsync(It.IsAny<DataTableQueryRequestDto>(), It.IsAny<DataTableDefinitionDto>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new IOException("internal fixture detail"));
            registry.Setup(x => x.Resolve("WeatherForecasts")).Returns(provider.Object);
            var logger = new RecordingLogger<DataTableExportJob>();
            var storage = new ExportFileStorage(Options.Create(new DataTableExportOptions { OutputDirectory = directory.FullName }),
                new RecordingLogger<ExportFileStorage>(), TimeProvider.System);
            var job = new DataTableExportJob(repository.Object, registry.Object, storage, logger);
            await FluentActions.Awaiting(() => job.ExecuteAsync(requestId, 7, Token)).Should().ThrowAsync<InvalidOperationException>();
            repository.Verify(x => x.CompleteExportRequestAsync(requestId, It.IsAny<Guid>(), "Failed", null, null,
                DataTableErrors.ExportFailed().Message, It.Is<CancellationToken>(t => !t.IsCancellationRequested)), Times.Once);
            repository.Verify(x => x.CompleteExportRequestAsync(requestId, It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
            provider.Verify(x => x.ExecuteAsync(It.IsAny<DataTableQueryRequestDto>(), It.IsAny<DataTableDefinitionDto>(), It.IsAny<CancellationToken>()), Times.Once);
            provider.VerifyNoOtherCalls();
            logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Error && e.Exception is IOException);
            Directory.GetFiles(directory.FullName, "*", SearchOption.AllDirectories).Should().BeEmpty();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task XlsxExport_PreservesNativeDateUnsignedAndFloatCellsWithoutLosingPrecision()
    {
        var requestId = Guid.NewGuid();
        var directory = Directory.CreateTempSubdirectory("qa484-");
        try
        {
            var baseDefinition = DataTableExportTests.Definition();
            var definition = baseDefinition with
            {
                Columns = [.. baseDefinition.Columns,
                    baseDefinition.Columns[0] with { Key = "Amount", Title = "Amount", DataType = "number", Order = 4 },
                    baseDefinition.Columns[1] with { Key = "Moment", Title = "Moment", DataType = "datetime", Order = 5 }]
            };
            var (repository, registry, _) = DataTableExportTests.ExportMocks();
            repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<DataTableDefinitionDto>.Success(definition));
            repository.Setup(x => x.GetExportRequestAsync(7, requestId, Token)).ReturnsAsync(
                Result<ExportRequestRecord>.Success(DataTableExportTests.Record(requestId) with { Format = "xlsx" }));
            repository.Setup(x => x.ClaimExportRequestAsync(7, requestId, It.IsAny<Guid>(), Token))
                .ReturnsAsync(Result<bool>.Success(true));
            repository.Setup(x => x.CompleteExportRequestAsync(requestId, It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Success());
            var firstDate = new DateOnly(1900, 3, 1);
            var earlierDate = firstDate.AddDays(-1);
            var firstMoment = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Unspecified);
            var zonedMoment = DateTime.SpecifyKind(firstMoment, DateTimeKind.Utc);
            var provider = new Mock<IGridDataProvider>(MockBehavior.Strict);
            provider.Setup(x => x.ExecuteAsync(It.IsAny<DataTableQueryRequestDto>(), definition, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<PaginatedResponse<Dictionary<string, object>>>.Success(PaginatedResponse<Dictionary<string, object>>.Create(
                [
                    new() { ["Id"] = 999_999_999_999_999UL, ["Date"] = firstDate, ["Summary"] = "native", ["Amount"] = 1.25f, ["Moment"] = firstMoment },
                    new() { ["Id"] = 1_000_000_000_000_000UL, ["Date"] = earlierDate, ["Summary"] = "exact", ["Amount"] = 0f, ["Moment"] = zonedMoment }
                ], 1, 2, 2)));
            registry.Setup(x => x.Resolve("WeatherForecasts")).Returns(provider.Object);
            var storage = new ExportFileStorage(Options.Create(new DataTableExportOptions { OutputDirectory = directory.FullName }),
                new RecordingLogger<ExportFileStorage>(), TimeProvider.System);
            var job = new DataTableExportJob(repository.Object, registry.Object, storage, new RecordingLogger<DataTableExportJob>());
            await job.ExecuteAsync(requestId, 7, Token);
            var name = $"WeatherForecasts-{requestId:N}.xlsx";
            var path = Path.Combine(directory.FullName, name);
            repository.Verify(x => x.CompleteExportRequestAsync(requestId, It.IsAny<Guid>(), "Completed", path, name, null,
                It.IsAny<CancellationToken>()), Times.Once);
            var download = (await storage.OpenReadAsync(path, name, Token)).ShouldSucceed();
            await using (download.Content)
            using (var zip = new ZipArchive(download.Content, ZipArchiveMode.Read, leaveOpen: true))
            using (var sheetStream = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open())
            {
                var sheet = XDocument.Load(sheetStream);
                var ns = sheet.Root!.Name.Namespace;
                XElement Cell(string reference) => sheet.Descendants(ns + "c").Single(c => (string?)c.Attribute("r") == reference);
                string? Text(string reference) => Cell(reference).Descendants(ns + "t").SingleOrDefault()?.Value;
                string? Value(string reference) => Cell(reference).Element(ns + "v")?.Value;
                sheet.Descendants(ns + "f").Should().BeEmpty();
                // SpreadsheetML numeric cells use the default type or an explicit n; a shared-string
                // index in <v> is not an encoded number. Exact text must be an inline string.
                foreach (var reference in new[] { "A2", "B2", "D2", "D3", "E2" })
                    ((string?)Cell(reference).Attribute("t") is null or "n").Should().BeTrue();
                foreach (var reference in new[] { "A3", "B3", "E3" })
                    ((string?)Cell(reference).Attribute("t")).Should().Be("inlineStr");
                decimal.Parse(Value("A2")!, NumberStyles.Float, CultureInfo.InvariantCulture).Should().Be(999_999_999_999_999m);
                Text("A3").Should().Be("1000000000000000");
                double.Parse(Value("B2")!, CultureInfo.InvariantCulture).Should().Be(firstDate.ToDateTime(TimeOnly.MinValue).ToOADate());
                Cell("B2").Attribute("s").Should().NotBeNull();
                Text("B3").Should().Be(earlierDate.ToString("O", CultureInfo.InvariantCulture));
                double.Parse(Value("D2")!, CultureInfo.InvariantCulture).Should().Be(1.25d);
                double.Parse(Value("D3")!, CultureInfo.InvariantCulture).Should().Be(0d);
                double.Parse(Value("E2")!, CultureInfo.InvariantCulture).Should().Be(firstMoment.ToOADate());
                Text("E3").Should().Be(zonedMoment.ToString("O", CultureInfo.InvariantCulture));
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
