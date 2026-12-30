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
    public void GeneratedCatalogLookupsReturnExactMetadataAndRejectMissingCodes()
    {
        foreach (var catalog in Catalogs())
            catalog.VerifyLookups();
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
        Capture(nameof(AuthErrors), AuthErrors.ErrorCatalog.Entries, AuthErrors.ErrorCatalog.TryGet, static entry => (entry.Code, entry.Type)),
        Capture(nameof(CommonErrors), CommonErrors.ErrorCatalog.Entries, CommonErrors.ErrorCatalog.TryGet, static entry => (entry.Code, entry.Type)),
        Capture(nameof(DataTableErrors), DataTableErrors.ErrorCatalog.Entries, DataTableErrors.ErrorCatalog.TryGet, static entry => (entry.Code, entry.Type)),
        Capture(nameof(DocumentErrors), DocumentErrors.ErrorCatalog.Entries, DocumentErrors.ErrorCatalog.TryGet, static entry => (entry.Code, entry.Type)),
        Capture(nameof(DocumentFileErrors), DocumentFileErrors.ErrorCatalog.Entries, DocumentFileErrors.ErrorCatalog.TryGet, static entry => (entry.Code, entry.Type)),
        Capture(nameof(DocumentSeriesErrors), DocumentSeriesErrors.ErrorCatalog.Entries, DocumentSeriesErrors.ErrorCatalog.TryGet, static entry => (entry.Code, entry.Type)),
        Capture(nameof(ImportErrors), ImportErrors.ErrorCatalog.Entries, ImportErrors.ErrorCatalog.TryGet, static entry => (entry.Code, entry.Type)),
        Capture(nameof(JobsErrors), JobsErrors.ErrorCatalog.Entries, JobsErrors.ErrorCatalog.TryGet, static entry => (entry.Code, entry.Type)),
        Capture(nameof(LabCustomFieldErrors), LabCustomFieldErrors.ErrorCatalog.Entries, LabCustomFieldErrors.ErrorCatalog.TryGet, static entry => (entry.Code, entry.Type)),
        Capture(nameof(LabRequestErrors), LabRequestErrors.ErrorCatalog.Entries, LabRequestErrors.ErrorCatalog.TryGet, static entry => (entry.Code, entry.Type)),
        Capture(nameof(LabRequestGridErrors), LabRequestGridErrors.ErrorCatalog.Entries, LabRequestGridErrors.ErrorCatalog.TryGet, static entry => (entry.Code, entry.Type)),
        Capture(nameof(LabRequestImportErrors), LabRequestImportErrors.ErrorCatalog.Entries, LabRequestImportErrors.ErrorCatalog.TryGet, static entry => (entry.Code, entry.Type)),
        Capture(nameof(LabRequestOutboxErrors), LabRequestOutboxErrors.ErrorCatalog.Entries, LabRequestOutboxErrors.ErrorCatalog.TryGet, static entry => (entry.Code, entry.Type)),
        Capture(nameof(OrganizationErrors), OrganizationErrors.ErrorCatalog.Entries, OrganizationErrors.ErrorCatalog.TryGet, static entry => (entry.Code, entry.Type)),
        Capture(nameof(OrganizationJobErrors), OrganizationJobErrors.ErrorCatalog.Entries, OrganizationJobErrors.ErrorCatalog.TryGet, static entry => (entry.Code, entry.Type)),
        Capture(nameof(OrganizationNotificationErrors), OrganizationNotificationErrors.ErrorCatalog.Entries, OrganizationNotificationErrors.ErrorCatalog.TryGet, static entry => (entry.Code, entry.Type)),
        Capture(nameof(OrganizationSettingsErrors), OrganizationSettingsErrors.ErrorCatalog.Entries, OrganizationSettingsErrors.ErrorCatalog.TryGet, static entry => (entry.Code, entry.Type)),
        Capture(nameof(PdfReportErrors), PdfReportErrors.ErrorCatalog.Entries, PdfReportErrors.ErrorCatalog.TryGet, static entry => (entry.Code, entry.Type)),
        Capture(nameof(PdfReportJobErrors), PdfReportJobErrors.ErrorCatalog.Entries, PdfReportJobErrors.ErrorCatalog.TryGet, static entry => (entry.Code, entry.Type)),
        Capture(nameof(ScaledNumberErrors), ScaledNumberErrors.ErrorCatalog.Entries, ScaledNumberErrors.ErrorCatalog.TryGet, static entry => (entry.Code, entry.Type)),
        Capture(nameof(WeatherErrors), WeatherErrors.ErrorCatalog.Entries, WeatherErrors.ErrorCatalog.TryGet, static entry => (entry.Code, entry.Type)),
    ];

    private delegate bool TryFind<T>(string? code, out T metadata) where T : struct;

    private static Catalog Capture<T>(string owner, IReadOnlyList<T> entries,
        TryFind<T> lookup, Func<T, (string Code, ErrorType Type)> select) where T : struct =>
        new(owner, entries.Select(select).ToArray(), () => VerifyLookups(entries, lookup, select));

    private static void VerifyLookups<T>(IReadOnlyList<T> entries,
        TryFind<T> lookup, Func<T, (string Code, ErrorType Type)> select) where T : struct
    {
        var codes = entries.Select(entry => select(entry).Code).ToHashSet(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            var expected = select(entry);
            Assert.True(lookup(expected.Code, out var actual));
            Assert.Equal(expected, select(actual));

            // Lookup is ordinal, not case insensitive. Do not treat a separately declared
            // case-sensitive code as missing.
            var changedCase = expected.Code.ToLowerInvariant();
            if (!codes.Contains(changedCase))
                AssertMissing(lookup, changedCase);
        }

        AssertMissing(lookup, null);
        AssertMissing(lookup, string.Empty);
        var unknown = "__CATALOG_UNKNOWN__";
        while (codes.Contains(unknown))
            unknown += "_";
        AssertMissing(lookup, unknown);
    }

    private static void AssertMissing<T>(TryFind<T> lookup, string? code) where T : struct
    {
        Assert.False(lookup(code, out var metadata));
        Assert.Equal(default(T), metadata);
    }

    private sealed record Catalog(string Owner, (string Code, ErrorType Type)[] Entries, Action VerifyLookups);
}
