using System.Text;
using System.Text.RegularExpressions;
using BuildingBlocks.Infrastructure.Documents;
using QuestPDF.Infrastructure;
using Xunit;

namespace Arquitectura.Tests.Documents;

public sealed class PdfReportRendererTests
{
    static PdfReportRendererTests() => QuestPDF.Settings.License = LicenseType.Community;

    [Fact]
    public void Render_EmptyReport_WritesOnePageAndLeavesStreamOpen()
    {
        using var output = new MemoryStream();
        PdfReportRenderer.Render(Report(), output, TestContext.Current.CancellationToken);

        var pdf = VerifyPdf(output);
        Assert.Equal(1, PageCount(pdf));
        Assert.True(output.CanWrite);
        Assert.Contains("/Title (Informe de laboratorio)", pdf);
    }

    [Fact]
    public void Render_SmallReport_WritesOnePage()
    {
        using var output = new MemoryStream();
        PdfReportRenderer.Render(Report(new("Medición", 1234.56m), new("Ajuste", -10.25m)),
            output, TestContext.Current.CancellationToken);

        Assert.Equal(1, PageCount(VerifyPdf(output)));
    }

    [Fact]
    public void Render_MaxRows_WritesMultiplePages()
    {
        var rows = Enumerable.Range(1, PdfReportRenderer.MaxRows)
            .Select(index => new PdfReportRow($"Registro {index}", index / 100m)).ToArray();
        using var output = new MemoryStream();

        PdfReportRenderer.Render(Report(rows), output, TestContext.Current.CancellationToken);

        var pdf = VerifyPdf(output);
        var pageCount = PageCount(pdf);
        Assert.True(pageCount > 1);
        Assert.Contains($"/Count {pageCount}", pdf);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("a\nb")]
    public void Render_InvalidText_RejectsBeforeWriting(string value)
    {
        using var output = new MemoryStream();
        Assert.Throws<ArgumentException>(() => PdfReportRenderer.Render(
            Report(new PdfReportRow(value, 1)), output, TestContext.Current.CancellationToken));
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public void Render_OverLimit_RejectsBeforeWriting()
    {
        using var output = new MemoryStream();
        var rows = Enumerable.Repeat(new PdfReportRow("Registro", 0), PdfReportRenderer.MaxRows + 1).ToArray();
        Assert.Throws<ArgumentException>(() => PdfReportRenderer.Render(
            Report(rows), output, TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>(() => PdfReportRenderer.Render(
            Report(new PdfReportRow(new string('x', PdfReportRenderer.MaxDescriptionLength + 1), 0)),
            output, TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>(() => PdfReportRenderer.Render(
            Report() with { Title = new string('x', 101) }, output, TestContext.Current.CancellationToken));
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public void Render_InvalidValues_RejectsBeforeWriting()
    {
        using var output = new MemoryStream();
        foreach (var value in new[] { PdfReportRenderer.MaxAbsoluteValue + 0.01m, -PdfReportRenderer.MaxAbsoluteValue - 0.01m, 1.001m })
            Assert.Throws<ArgumentException>(() => PdfReportRenderer.Render(
                Report(new PdfReportRow("Registro", value)), output, TestContext.Current.CancellationToken));
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public void Render_UnwritableStream_Rejects()
    {
        using var output = new MemoryStream([], writable: false);
        Assert.Throws<ArgumentException>(() => PdfReportRenderer.Render(
            Report(), output, TestContext.Current.CancellationToken));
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

    [Fact]
    public void Render_WriteFails_PropagatesIoFailureWithoutClosingDestination()
    {
        using var output = new FailingStream();
        var failure = Assert.Throws<IOException>(() => PdfReportRenderer.Render(
            Report(), output, TestContext.Current.CancellationToken));

        Assert.Equal("Deliberate write failure", failure.Message);
        Assert.True(output.CanWrite);
    }

    [Fact]
    public void Render_CancelledDuringNativeWrite_DiscardOutput()
    {
        using var source = new CancellationTokenSource();
        using var output = new CancellingStream(source);

        Assert.Throws<OperationCanceledException>(() => PdfReportRenderer.Render(
            Report(), output, source.Token));
        Assert.True(output.CanWrite);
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

    private sealed class FailingStream : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count) =>
            throw new IOException("Deliberate write failure");

        public override void Write(ReadOnlySpan<byte> buffer) =>
            throw new IOException("Deliberate write failure");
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
