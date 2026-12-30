using Arquitectura.Host.Web.Jobs;
using BuildingBlocks.Abstractions.Errors;
using Modules.Auth.Errors;
using Modules.DataTable.Errors;
using Modules.DataTable.Scoped;
using Modules.Documents.Errors;
using Modules.LabRequests.Errors;
using Modules.LabRequests.Importing;
using Modules.Notifications.Errors;
using Modules.Organizations.Errors;
using Modules.Weather.Errors;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Errors;

/// <summary>Validates generated error identities without invoking factories or discovering assemblies.</summary>
public sealed class GeneratedErrorCatalogContractTests
{
    [Fact]
    public void EveryCatalogContainsUniqueNonemptyCodesInOrdinalOrder()
    {
        foreach (var catalog in Catalogs())
        {
            Assert.NotEmpty(catalog.Entries);
            var codes = catalog.Entries.Select(entry => entry.Code).ToArray();
            Assert.Equal(codes.Order(StringComparer.Ordinal).ToArray(), codes);
            Assert.Equal(codes.Length, codes.Distinct(StringComparer.Ordinal).Count());
            Assert.All(catalog.Entries, entry =>
            {
                Assert.False(string.IsNullOrWhiteSpace(entry.Code), catalog.Owner);
                Assert.NotEqual(ErrorType.None, entry.Type);
            });
        }
    }

    [Fact]
    public void SharedErrorCodesRetainTheirExplicitOwnersAndCategories()
    {
        var actual = Catalogs()
            .SelectMany(catalog => catalog.Entries.Select(entry => (catalog.Owner, entry.Code, entry.Type)))
            .GroupBy(entry => entry.Code, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .SelectMany(group => group)
            .ToArray();

        // Shared identities intentionally cross module boundaries. A new shared code, different
        // owner, or conflicting category requires an explicit reviewed contract update.
        (string Owner, string Code, ErrorType Type)[] expected =
        [
            (nameof(LabRequestOutboxErrors), "LAB_OUTBOX_LEASE_LOST", ErrorType.Conflict),
            (nameof(OrganizationNotificationErrors), "LAB_OUTBOX_LEASE_LOST", ErrorType.Conflict),
            (nameof(LabRequestErrors), "ORGANIZATION_FORBIDDEN", ErrorType.Forbidden),
            (nameof(LabRequestGridErrors), "ORGANIZATION_FORBIDDEN", ErrorType.Forbidden),
            (nameof(OrganizationErrors), "ORGANIZATION_FORBIDDEN", ErrorType.Forbidden),
            (nameof(OrganizationNotificationErrors), "ORGANIZATION_FORBIDDEN", ErrorType.Forbidden),
            (nameof(LabRequestErrors), "ORGANIZATION_NOT_FOUND", ErrorType.NotFound),
            (nameof(LabRequestGridErrors), "ORGANIZATION_NOT_FOUND", ErrorType.NotFound),
            (nameof(OrganizationErrors), "ORGANIZATION_NOT_FOUND", ErrorType.NotFound),
            (nameof(OrganizationNotificationErrors), "ORGANIZATION_NOT_FOUND", ErrorType.NotFound),
            (nameof(LabRequestErrors), "ORGANIZATION_SCOPE_REQUIRED", ErrorType.Validation),
            (nameof(OrganizationErrors), "ORGANIZATION_SCOPE_REQUIRED", ErrorType.Validation),
            (nameof(OrganizationNotificationErrors), "ORGANIZATION_SCOPE_REQUIRED", ErrorType.Validation),
        ];

        Assert.Equal(expected.OrderBy(entry => entry.Code, StringComparer.Ordinal)
                .ThenBy(entry => entry.Owner, StringComparer.Ordinal).ToArray(),
            actual.OrderBy(entry => entry.Code, StringComparer.Ordinal)
                .ThenBy(entry => entry.Owner, StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void CommonAndJobsCatalogsPreserveExistingClientIdentities()
    {
        (string Code, ErrorType Type)[] jobs =
        [
            ("JOB_NOT_FOUND", ErrorType.NotFound),
            ("JOB_STATE_CONFLICT", ErrorType.Conflict),
            ("JOBS_API_FORBIDDEN", ErrorType.Forbidden),
            ("JOBS_UNAVAILABLE", ErrorType.Failure),
            ("RECURRING_JOB_NOT_FOUND", ErrorType.NotFound),
        ];
        Assert.Equal(jobs.OrderBy(entry => entry.Code, StringComparer.Ordinal).ToArray(),
            JobsErrors.ErrorCatalog.Entries.Select(entry => (entry.Code, entry.Type)).ToArray());

        (string Code, ErrorType Type)[] common =
        [
            ("AUTH_REQUIRED", ErrorType.Unauthorized),
            ("DATABASE_COLUMN_MISSING", ErrorType.Unexpected),
            ("DATABASE_CONSTRAINT_VIOLATION", ErrorType.Conflict),
            ("DATABASE_DATA_INVALID", ErrorType.Validation),
            ("DATABASE_DEADLOCK", ErrorType.Unexpected),
            ("DATABASE_ERROR", ErrorType.Unexpected),
            ("DATABASE_OBJECT_MISSING", ErrorType.Unexpected),
            ("DATABASE_PERMISSION_DENIED", ErrorType.Unexpected),
            ("DATABASE_PROCEDURE_MISSING", ErrorType.Unexpected),
            ("DATABASE_QUERY_INVALID", ErrorType.Unexpected),
            ("DATABASE_TIMEOUT", ErrorType.Timeout),
            ("DATABASE_UNAVAILABLE", ErrorType.Unexpected),
            ("VALIDATION_ERROR", ErrorType.Validation),
        ];
        Assert.Equal(common.OrderBy(entry => entry.Code, StringComparer.Ordinal).ToArray(),
            CommonErrors.ErrorCatalog.Entries.Select(entry => (entry.Code, entry.Type)).ToArray());
    }

    // Explicit, test-only projections preserve module boundaries and make new factory owners
    // an intentional review decision. No assembly scans or runtime registry.
    private static Catalog[] Catalogs() =>
    [
        Capture(nameof(AuthErrors), AuthErrors.ErrorCatalog.Entries, static entry => (entry.Code, entry.Type)),
        Capture(nameof(CommonErrors), CommonErrors.ErrorCatalog.Entries, static entry => (entry.Code, entry.Type)),
        Capture(nameof(DataTableErrors), DataTableErrors.ErrorCatalog.Entries, static entry => (entry.Code, entry.Type)),
        Capture(nameof(DocumentErrors), DocumentErrors.ErrorCatalog.Entries, static entry => (entry.Code, entry.Type)),
        Capture(nameof(DocumentFileErrors), DocumentFileErrors.ErrorCatalog.Entries, static entry => (entry.Code, entry.Type)),
        Capture(nameof(DocumentSeriesErrors), DocumentSeriesErrors.ErrorCatalog.Entries, static entry => (entry.Code, entry.Type)),
        Capture(nameof(ImportErrors), ImportErrors.ErrorCatalog.Entries, static entry => (entry.Code, entry.Type)),
        Capture(nameof(JobsErrors), JobsErrors.ErrorCatalog.Entries, static entry => (entry.Code, entry.Type)),
        Capture(nameof(LabCustomFieldErrors), LabCustomFieldErrors.ErrorCatalog.Entries, static entry => (entry.Code, entry.Type)),
        Capture(nameof(LabRequestErrors), LabRequestErrors.ErrorCatalog.Entries, static entry => (entry.Code, entry.Type)),
        Capture(nameof(LabRequestGridErrors), LabRequestGridErrors.ErrorCatalog.Entries, static entry => (entry.Code, entry.Type)),
        Capture(nameof(LabRequestImportErrors), LabRequestImportErrors.ErrorCatalog.Entries, static entry => (entry.Code, entry.Type)),
        Capture(nameof(LabRequestOutboxErrors), LabRequestOutboxErrors.ErrorCatalog.Entries, static entry => (entry.Code, entry.Type)),
        Capture(nameof(OrganizationErrors), OrganizationErrors.ErrorCatalog.Entries, static entry => (entry.Code, entry.Type)),
        Capture(nameof(OrganizationJobErrors), OrganizationJobErrors.ErrorCatalog.Entries, static entry => (entry.Code, entry.Type)),
        Capture(nameof(OrganizationNotificationErrors), OrganizationNotificationErrors.ErrorCatalog.Entries, static entry => (entry.Code, entry.Type)),
        Capture(nameof(OrganizationSettingsErrors), OrganizationSettingsErrors.ErrorCatalog.Entries, static entry => (entry.Code, entry.Type)),
        Capture(nameof(PdfReportErrors), PdfReportErrors.ErrorCatalog.Entries, static entry => (entry.Code, entry.Type)),
        Capture(nameof(PdfReportJobErrors), PdfReportJobErrors.ErrorCatalog.Entries, static entry => (entry.Code, entry.Type)),
        Capture(nameof(ScaledNumberErrors), ScaledNumberErrors.ErrorCatalog.Entries, static entry => (entry.Code, entry.Type)),
        Capture(nameof(WeatherErrors), WeatherErrors.ErrorCatalog.Entries, static entry => (entry.Code, entry.Type)),
    ];

    private static Catalog Capture<T>(string owner, IReadOnlyList<T> entries,
        Func<T, (string Code, ErrorType Type)> select) =>
        new(owner, entries.Select(select).ToArray());

    private sealed record Catalog(string Owner, (string Code, ErrorType Type)[] Entries);
}
