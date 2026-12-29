using System.Collections;
using System.Text;
using System.Text.RegularExpressions;
using BuildingBlocks.Infrastructure.Documents;
using QuestPDF.Infrastructure;
using ResulTus;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using Xunit;

namespace Arquitectura.Tests.Documents;

public sealed class PdfReportRendererTests
{
    static PdfReportRendererTests() => QuestPDF.Settings.License = LicenseType.Community;
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(PdfReportLocale.EsEs, "Informe de solicitud")]
    [InlineData(PdfReportLocale.EnUs, "Request report")]
    public void Render_NeutralLineCountReportSupportsBothExplicitLocales(PdfReportLocale locale, string title)
    {
        using var output = new MemoryStream();
        var rows = Enumerable.Range(1, 50).Select(index => new PdfReportRow($"Registro {index} " + new string('x', 175), 1)).ToArray();
        var report = new PdfReport(title, "123 / A1", new DateOnly(2026, 12, 26), rows,
            "Solicitud ficticia", locale, PdfReportMeasure.LineCount);
        Assert.True(PdfReportRenderer.Render(report, output, Token).IsSuccess);
        var pdf = VerifyPdf(output);
        Assert.Contains($"/Title ({title})", pdf);
        Assert.True(PageCount(pdf) > 1);
    }

    [Fact]
    public void Render_InvalidLocaleSubjectOrMeasure_ReturnsTypedFailure()
    {
        using var output = new MemoryStream();
        AssertFailure(PdfReportRenderer.Render(Report() with { Locale = (PdfReportLocale)99 }, output, Token), "PDF_REPORT_INVALID");
        AssertFailure(PdfReportRenderer.Render(Report() with { Measure = (PdfReportMeasure)99 }, output, Token), "PDF_REPORT_INVALID");
        AssertFailure(PdfReportRenderer.Render(Report() with { Subject = new string('x', 201) }, output, Token), "PDF_REPORT_LIMIT_EXCEEDED");
        AssertFailure(PdfReportRenderer.Render(Report(new PdfReportRow("Line", 2)) with { Measure = PdfReportMeasure.LineCount },
            output, Token), "PDF_REPORT_VALUE_INVALID");
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public void Render_EmptyReport_WritesOnePageAndLeavesStreamOpen()
    {
        using var output = new MemoryStream();
        Assert.True(PdfReportRenderer.Render(Report(), output, Token).IsSuccess);

        var pdf = VerifyPdf(output);
        Assert.Equal(1, PageCount(pdf));
        Assert.True(output.CanWrite);
        Assert.Contains("/Title (Informe de laboratorio)", pdf);
    }

    [Fact]
    public void Render_SmallReport_WritesOnePage()
    {
        using var output = new MemoryStream();
        Assert.True(PdfReportRenderer.Render(Report(new("Medición", 1234.56m), new("Ajuste", -10.25m)),
            output, Token).IsSuccess);

        Assert.Equal(1, PageCount(VerifyPdf(output)));
    }

    [Fact]
    public void Render_MaxRows_WritesMultiplePages()
    {
        var rows = Enumerable.Range(1, PdfReportRenderer.MaxRows)
            .Select(index => new PdfReportRow($"Registro {index}", index / 100m)).ToArray();
        using var output = new MemoryStream();

        Assert.True(PdfReportRenderer.Render(Report(rows), output, Token).IsSuccess);

        var pdf = VerifyPdf(output);
        var pageCount = PageCount(pdf);
        Assert.True(pageCount > 1);
        Assert.Contains($"/Count {pageCount}", pdf);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("a\nb")]
    [InlineData(null)]
    public void Render_InvalidText_ReturnsFailureBeforeWriting(string? value)
    {
        using var output = new MemoryStream();
        AssertFailure(PdfReportRenderer.Render(Report(new PdfReportRow(value!, 1)), output, Token), "PDF_REPORT_INVALID");
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public void Render_NullArgumentsAndMalformedUnicode_ReturnFailureBeforeWriting()
    {
        using var output = new MemoryStream();
        AssertFailure(PdfReportRenderer.Render(null, output, Token), "PDF_REPORT_INVALID");
        AssertFailure(PdfReportRenderer.Render(Report() with { Rows = null! }, output, Token), "PDF_REPORT_INVALID");
        AssertFailure(PdfReportRenderer.Render(Report((PdfReportRow)null!), output, Token), "PDF_REPORT_INVALID");
        AssertFailure(PdfReportRenderer.Render(Report() with { Title = null! }, output, Token), "PDF_REPORT_INVALID");
        AssertFailure(PdfReportRenderer.Render(Report() with { Reference = "" }, output, Token), "PDF_REPORT_INVALID");
        AssertFailure(PdfReportRenderer.Render(Report(new PdfReportRow(new string((char)0xD800, 1), 0)), output, Token), "PDF_REPORT_INVALID");
        AssertFailure(PdfReportRenderer.Render(Report(new PdfReportRow(new string((char)0xDC00, 1), 0)), output, Token), "PDF_REPORT_INVALID");
        AssertFailure(PdfReportRenderer.Render(Report(new PdfReportRow(new string((char)0xD800, 1) + "x", 0)), output, Token), "PDF_REPORT_INVALID");
        AssertFailure(PdfReportRenderer.Render(Report(new PdfReportRow(char.ConvertFromUtf32(0x1F600), 0.001m)), output, Token), "PDF_REPORT_VALUE_INVALID");
        AssertFailure(PdfReportRenderer.Render(Report(), null, Token), "PDF_DESTINATION_INVALID");
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public void Render_FirstInvalidTextDoesNotInspectRowsOrReturnLaterError()
    {
        using var output = new MemoryStream();
        var report = Report() with { Title = "", Reference = new string('x', 81), Rows = new UnreadableRows() };
        AssertFailure(PdfReportRenderer.Render(report, output, Token), "PDF_REPORT_INVALID");
        AssertFailure(PdfReportRenderer.Render(report with { Title = new string('x', 101), Reference = "" }, output, Token),
            "PDF_REPORT_LIMIT_EXCEEDED");
        Assert.Equal(0, output.Length);
    }

    private sealed class UnreadableRows : IReadOnlyList<PdfReportRow>
    {
        public int Count => throw new InvalidOperationException("Rows were read before report metadata passed validation.");
        public PdfReportRow this[int index] => throw new InvalidOperationException("Unexpected row access.");
        public IEnumerator<PdfReportRow> GetEnumerator() => throw new InvalidOperationException("Unexpected enumeration.");
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Fact]
    public void Render_OverLimit_ReturnsTypedFailureBeforeWriting()
    {
        using var output = new MemoryStream();
        var rows = Enumerable.Repeat(new PdfReportRow("Registro", 0), PdfReportRenderer.MaxRows + 1).ToArray();
        AssertFailure(PdfReportRenderer.Render(Report(rows), output, Token), "PDF_REPORT_LIMIT_EXCEEDED");
        AssertFailure(PdfReportRenderer.Render(Report(new PdfReportRow(new string('x', PdfReportRenderer.MaxDescriptionLength + 1), 0)),
            output, Token), "PDF_REPORT_LIMIT_EXCEEDED");
        AssertFailure(PdfReportRenderer.Render(Report() with { Title = new string('x', 101) }, output, Token), "PDF_REPORT_LIMIT_EXCEEDED");
        AssertFailure(PdfReportRenderer.Render(Report() with { Reference = new string('x', 81) }, output, Token), "PDF_REPORT_LIMIT_EXCEEDED");
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public void Render_DishonestOrMutatedCollection_IsBoundedAndRejected()
    {
        using var output = new MemoryStream();
        var row = new PdfReportRow("Registro", 1);
        AssertFailure(PdfReportRenderer.Render(Report() with { Rows = new ReportRows(-1, [row]) }, output, Token), "PDF_REPORT_INVALID");
        AssertFailure(PdfReportRenderer.Render(Report() with { Rows = new ReportRows(0, [row]) }, output, Token), "PDF_REPORT_INVALID");
        AssertFailure(PdfReportRenderer.Render(Report() with { Rows = new ReportRows(1, [row], failBeforeEnumeration: true) },
            output, Token), "PDF_REPORT_INVALID");
        AssertFailure(PdfReportRenderer.Render(Report() with
        {
            Rows = new ReportRows(1, Enumerable.Repeat(row, PdfReportRenderer.MaxRows + 1))
        }, output, Token), "PDF_REPORT_LIMIT_EXCEEDED");
        AssertFailure(PdfReportRenderer.Render(Report() with { Rows = new ReportRows(2, Mutating()) }, output, Token), "PDF_REPORT_INVALID");
        Assert.Equal(0, output.Length);

        IEnumerable<PdfReportRow> Mutating()
        {
            yield return row;
            throw new InvalidOperationException("Fixture collection changed during enumeration.");
        }
    }

    [Fact]
    public void Render_InvalidValues_ReturnFailureBeforeWriting()
    {
        using var output = new MemoryStream();
        foreach (var value in new[] { PdfReportRenderer.MaxAbsoluteValue + 0.01m, -PdfReportRenderer.MaxAbsoluteValue - 0.01m, 1.001m })
            AssertFailure(PdfReportRenderer.Render(Report(new PdfReportRow("Registro", value)), output, Token), "PDF_REPORT_VALUE_INVALID");
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public void Render_UnwritableStream_ReturnsFailure()
    {
        using var output = new MemoryStream([], writable: false);
        AssertFailure(PdfReportRenderer.Render(Report(), output, Token), "PDF_DESTINATION_INVALID");
    }

    [Fact]
    public void Render_PreCancelled_DoesNotWrite()
    {
        using var output = new MemoryStream();
        using var source = new CancellationTokenSource();
        source.Cancel();
        Assert.Throws<OperationCanceledException>(() => PdfReportRenderer.Render(Report(), output, source.Token));
        Assert.Equal(0, output.Length);
    }

    [Theory]
    [InlineData("io")]
    [InlineData("permission")]
    [InlineData("disposed")]
    [InlineData("unsupported")]
    public void Render_WriteFails_ReturnsTypedFailureWithoutClosingDestination(string kind)
    {
        const string privateMessage = "Deliberate private write failure";
        using var output = new FailingStream(kind switch
        {
            "permission" => new UnauthorizedAccessException(privateMessage),
            "disposed" => new ObjectDisposedException(privateMessage),
            "unsupported" => new NotSupportedException(privateMessage),
            _ => new IOException(privateMessage)
        });
        var result = PdfReportRenderer.Render(Report(), output, Token);
        AssertFailure(result, "PDF_WRITE_FAILED");
        Assert.True(result.TryGetError(out var error));
        Assert.DoesNotContain("private", error.Message);
        Assert.True(output.CanWrite);
    }

    [Fact]
    public void Render_UnexpectedWriteBug_RemainsExceptional()
    {
        using var output = new FailingStream(new InvalidOperationException("Unexpected fixture fault"));
        Assert.Throws<InvalidOperationException>(() => PdfReportRenderer.Render(Report(), output, Token));
        Assert.True(output.CanWrite);
    }

    [Fact]
    public void Render_CancelledDuringNativeWrite_DiscardOutput()
    {
        using var source = new CancellationTokenSource();
        using var output = new CancellingStream(source);

        Assert.Throws<OperationCanceledException>(() => PdfReportRenderer.Render(Report(), output, source.Token));
        Assert.True(output.CanWrite);
    }

    [Fact]
    public void Render_ExactInclusiveTextAndValueBounds_AreAccepted()
    {
        using var output = new MemoryStream();
        var report = Report(new PdfReportRow(new string('x', PdfReportRenderer.MaxDescriptionLength), -PdfReportRenderer.MaxAbsoluteValue),
            new PdfReportRow("Upper boundary", PdfReportRenderer.MaxAbsoluteValue)) with
        {
            Title = new string('T', 100),
            Reference = new string('R', 80),
            Subject = new string('S', 200)
        };

        Assert.True(PdfReportRenderer.Render(report, output, Token).IsSuccess);
        Assert.True(PageCount(VerifyPdf(output)) >= 1);
        Assert.True(output.CanWrite);
    }

    [Fact]
    public void Render_PreCancelledRequestPrecedesDestinationValidation()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        Assert.Throws<OperationCanceledException>(() => PdfReportRenderer.Render(null, null, source.Token));
    }

    [Fact]
    public void Render_CancellationDuringSnapshot_StopsBeforeNextCollectionRead()
    {
        using var source = new CancellationTokenSource();
        using var output = new MemoryStream();
        var reads = 0;
        var report = Report() with { Rows = new ReportRows(2, Rows()) };

        Assert.Throws<OperationCanceledException>(() => PdfReportRenderer.Render(report, output, source.Token));
        Assert.Equal(1, reads);
        Assert.Equal(0, output.Length);
        Assert.True(output.CanWrite);

        IEnumerable<PdfReportRow> Rows()
        {
            reads++;
            source.Cancel();
            yield return new PdfReportRow("First", 1m);
            reads++;
            yield return new PdfReportRow("Second", 2m);
        }
    }

    [Fact]
    public void Render_CancellationAtSnapshotCompletion_DoesNotStartWriting()
    {
        using var source = new CancellationTokenSource();
        using var output = new MemoryStream();
        var report = Report() with { Rows = new ReportRows(0, Rows()) };

        Assert.Throws<OperationCanceledException>(() => PdfReportRenderer.Render(report, output, source.Token));
        Assert.Equal(0, output.Length);
        Assert.True(output.CanWrite);

        IEnumerable<PdfReportRow> Rows()
        {
            source.Cancel();
            yield break;
        }
    }

    [Theory]
    [InlineData(PdfReportLocale.EsEs, "Referencia", "Fecha", "Asunto", "N.º", "Descripción", "Valor",
        "05/03/2026", "1.234,56", "-10,25", "1.224,31")]
    [InlineData(PdfReportLocale.EnUs, "Reference", "Date", "Subject", "No.", "Description", "Value",
        "03/05/2026", "1,234.56", "-10.25", "1,224.31")]
    public void Render_ActualValueReport_UsesLocalizedContentRowsAndExactSignedTotal(PdfReportLocale locale,
        string referenceLabel, string dateLabel, string subjectLabel, string indexLabel, string descriptionLabel,
        string valueLabel, string formattedDate, string positive, string negative, string total)
    {
        var report = new PdfReport("LAB Fixture", "REF-42", new DateOnly(2026, 3, 5),
            [new PdfReportRow("ALFA", 1234.56m), new PdfReportRow("BETA", -10.25m)], "Synthetic subject", locale);
        var text = Assert.Single(ExtractText(report));

        Assert.Contains("LAB Fixture", text);
        Assert.Contains($"{referenceLabel}: REF-42", text);
        Assert.Contains($"{dateLabel}: {formattedDate}", text);
        Assert.Contains($"{subjectLabel}: Synthetic subject", text);
        Assert.Contains(indexLabel, text);
        Assert.Contains(descriptionLabel, text);
        Assert.Contains(valueLabel, text);
        Assert.Contains($"1 ALFA {positive}", text);
        Assert.Contains($"2 BETA {negative}", text);
        Assert.True(text.IndexOf("ALFA", StringComparison.Ordinal) < text.IndexOf("BETA", StringComparison.Ordinal));
        Assert.Contains($"Total: {total}", text);
        Assert.Contains(locale == PdfReportLocale.EsEs ? "Página 1 de 1" : "Page 1 of 1", text);
    }

    [Theory]
    [InlineData(PdfReportLocale.EsEs, "Descripción", "Valor", "Total líneas: 2")]
    [InlineData(PdfReportLocale.EnUs, "Description", "Value", "Total lines: 2")]
    public void Render_ActualLineCountReport_OmitsValueColumnAndCountsRows(PdfReportLocale locale,
        string descriptionLabel, string valueLabel, string totalLabel)
    {
        var report = new PdfReport("Count fixture", "COUNT-2", new DateOnly(2026, 3, 5),
            [new PdfReportRow("ALFA", 1m), new PdfReportRow("BETA", 1m)], Locale: locale, Measure: PdfReportMeasure.LineCount);
        var text = Assert.Single(ExtractText(report));

        Assert.Contains(descriptionLabel, text);
        Assert.DoesNotContain(valueLabel, text);
        Assert.Contains("1 ALFA", text);
        Assert.Contains("2 BETA", text);
        Assert.Contains(totalLabel, text);
        Assert.DoesNotContain("1.00", text);
        Assert.DoesNotContain("1,00", text);
        Assert.DoesNotContain(locale == PdfReportLocale.EsEs ? "Asunto:" : "Subject:", text);
    }

    [Fact]
    public void Render_ActualEmptyReports_DisplayLocalizedNoRecordsAndZeroTotal()
    {
        var report = new PdfReport("Empty fixture", "EMPTY-0", new DateOnly(2026, 3, 5), []);
        var es = Assert.Single(ExtractText(report));
        var en = Assert.Single(ExtractText(report with { Locale = PdfReportLocale.EnUs }));

        Assert.Contains("Sin registros.", es);
        Assert.Contains("Total: 0,00", es);
        Assert.Contains("No records.", en);
        Assert.Contains("Total: 0.00", en);
    }

    [Fact]
    public void Render_ActualMultipageReport_RepeatsUsefulHeadersAndNumberedFootersWithoutLosingRows()
    {
        var rows = Enumerable.Range(1, 80).Select(index => new PdfReportRow(System.FormattableString.Invariant($"ROW-{index:000}"), 1m)).ToArray();
        var report = new PdfReport("Paged fixture", "PAGES-80", new DateOnly(2026, 3, 5), rows,
            Locale: PdfReportLocale.EnUs, Measure: PdfReportMeasure.LineCount);
        var pages = ExtractText(report);

        Assert.True(pages.Count > 1);
        for (var index = 0; index < pages.Count; index++)
        {
            Assert.Contains("Paged fixture", pages[index]);
            Assert.Contains("Reference: PAGES-80", pages[index]);
            Assert.Contains("Description", pages[index]);
            Assert.Contains(System.FormattableString.Invariant($"Page {index + 1} of {pages.Count}"), pages[index]);
            Assert.DoesNotContain("No records.", pages[index]);
        }
        var all = string.Join(" ", pages);
        foreach (var row in rows)
            Assert.Equal(1, Regex.Matches(all, Regex.Escape(row.Description), RegexOptions.None, TimeSpan.FromSeconds(1)).Count);
        Assert.Contains("80 ROW-080", pages[^1]);
        Assert.Contains("Total lines: 80", pages[^1]);
    }

    private static IReadOnlyList<string> ExtractText(PdfReport report)
    {
        using var output = new MemoryStream();
        Assert.True(PdfReportRenderer.Render(report, output, Token).IsSuccess);
        output.Position = 0;
        using var document = PdfDocument.Open(output);
        return document.GetPages().Select(page => string.Join(" ", ContentOrderTextExtractor.GetText(page)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))).ToArray();
    }

    private sealed class ReportRows(int count, IEnumerable<PdfReportRow> rows, bool failBeforeEnumeration = false) : IReadOnlyList<PdfReportRow>
    {
        public int Count => count;
        public PdfReportRow this[int index] => rows.ElementAt(index);
        public IEnumerator<PdfReportRow> GetEnumerator() => failBeforeEnumeration
            ? throw new InvalidOperationException("Fixture collection cannot be enumerated.") : rows.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class CancellingStream(CancellationTokenSource source) : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count)
        {
            base.Write(buffer, offset, count);
            source.Cancel();
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            base.Write(buffer);
            source.Cancel();
        }
    }

    private sealed class FailingStream(Exception exception) : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count) => throw exception;
        public override void Write(ReadOnlySpan<byte> buffer) => throw exception;
    }

    private static void AssertFailure(Result result, string code)
    {
        Assert.True(result.TryGetError(out var error));
        Assert.Equal(code, error.Code);
    }

    private static PdfReport Report(params PdfReportRow[] rows) =>
        new("Informe de laboratorio", "LAB-11a", new DateOnly(2026, 12, 26), rows);

    private static string VerifyPdf(MemoryStream output)
    {
        var pdf = Encoding.Latin1.GetString(output.ToArray());
        Assert.StartsWith("%PDF-", pdf);
        Assert.EndsWith("%%EOF", pdf.TrimEnd());
        return pdf;
    }

    private static int PageCount(string pdf) => Regex.Matches(pdf, @"/Type\s*/Page\b").Count;
}
