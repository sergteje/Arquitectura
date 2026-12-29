using BuildingBlocks.Infrastructure.Documents;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Arquitectura.Tests.Documents;

public sealed class DocumentInfrastructureDataContractTests
{
    [Fact]
    public void ReportDefaults_PreserveOrderedExactData()
    {
        var date = new DateOnly(2026, 12, 27);
        PdfReportRow[] rows = [new("First", -12.34m), new("Second", 0.0001m)];
        var report = new PdfReport("Synthetic report", "REF-1", date, rows);

        Assert.Equal("Synthetic report", report.Title);
        Assert.Equal("REF-1", report.Reference);
        Assert.Equal(date, report.Date);
        Assert.Null(report.Subject);
        Assert.Equal(PdfReportLocale.EsEs, report.Locale);
        Assert.Equal(PdfReportMeasure.Value, report.Measure);
        Assert.Collection(report.Rows,
            row =>
            {
                Assert.Equal("First", row.Description);
                Assert.Equal(-12.34m, row.Value);
            },
            row =>
            {
                Assert.Equal("Second", row.Description);
                Assert.Equal(0.0001m, row.Value);
            });
    }

    [Fact]
    public void Copy_ChangesPresentationWithoutReplacingOriginalData()
    {
        var original = new PdfReport("Title", "REF-2", new DateOnly(2026, 12, 27),
            [new PdfReportRow("Line", 1m)]);
        var copy = original with
        {
            Subject = "Subject",
            Locale = PdfReportLocale.EnUs,
            Measure = PdfReportMeasure.LineCount
        };

        Assert.Equal("Subject", copy.Subject);
        Assert.Equal(PdfReportLocale.EnUs, copy.Locale);
        Assert.Equal(PdfReportMeasure.LineCount, copy.Measure);
        Assert.Equal(original.Title, copy.Title);
        Assert.Equal(original.Reference, copy.Reference);
        Assert.Equal(original.Date, copy.Date);
        Assert.Same(original.Rows, copy.Rows);
        Assert.Null(original.Subject);
        Assert.Equal(PdfReportLocale.EsEs, original.Locale);
        Assert.Equal(PdfReportMeasure.Value, original.Measure);
    }

    [Fact]
    public void StorageOptions_DefaultHasNoRoot()
    {
        Assert.Null(new PrivateDocumentStorageOptions().RootDirectory);
    }

    [Fact]
    public void StorageOptions_BindInMemoryRootWithoutAccessingStorage()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Documents:Storage:RootDirectory"] = "synthetic-root-label"
        }).Build();
        var options = new PrivateDocumentStorageOptions();

        configuration.GetSection("Documents:Storage").Bind(options);

        Assert.Equal("synthetic-root-label", options.RootDirectory);
    }
}
