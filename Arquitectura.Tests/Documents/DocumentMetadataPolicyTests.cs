using BuildingBlocks.Abstractions.Documents;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Documents;

public sealed class DocumentMetadataPolicyTests
{
    [Theory]
    [InlineData("informe.pdf", "application/pdf", "application/pdf")]
    [InlineData("medición.csv", "text/csv; charset=utf-8", "text/csv")]
    [InlineData("medición.csv", "text/csv;charset=UTF-8", "text/csv")]
    [InlineData("medición.csv", "text/csv;charset=iso-8859-1", null)]
    [InlineData("medición.csv", "text/csv; random=value", null)]
    [InlineData("test.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    [InlineData("../informe.pdf", "application/pdf", null)]
    [InlineData(@"..\informe.pdf", "application/pdf", null)]
    [InlineData("C:informe.pdf", "application/pdf", null)]
    [InlineData("informe.pdf", "text/csv", null)]
    [InlineData("informe.html", "text/html", null)]
    [InlineData("informe\r.pdf", "application/pdf", null)]
    public void FileNameAndDeclaredMimeMustAgree(string name, string mime, string? expected)
    {
        var result = DocumentFilePolicy.ValidateMetadata(name, mime);
        if (expected is null)
            AssertFailure(result, "DOCUMENT_INVALID");
        else
            Assert.Equal(expected, Value(result));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void MissingFileNameIsAValidationResult(string? name)
    {
        AssertFailure(DocumentFilePolicy.ValidateMetadata(name, DocumentFilePolicy.Pdf), "DOCUMENT_INVALID");
    }

    [Fact]
    public void FileNameMaximumLengthIsInclusive()
    {
        string accepted = new string('a', 116) + ".pdf";
        string beyond = new string('a', 117) + ".pdf";

        Assert.Equal(DocumentFilePolicy.Pdf, Value(DocumentFilePolicy.ValidateMetadata(accepted, DocumentFilePolicy.Pdf)));
        AssertFailure(DocumentFilePolicy.ValidateMetadata(beyond, DocumentFilePolicy.Pdf), "DOCUMENT_INVALID");
    }

    [Fact]
    public void MimeLengthAndParameterPolicyAreExplicit()
    {
        var csvMime = DocumentFilePolicy.Csv.PadRight(150);
        Assert.Equal(DocumentFilePolicy.Csv, Value(DocumentFilePolicy.ValidateMetadata("sample.csv", csvMime)));
        AssertFailure(DocumentFilePolicy.ValidateMetadata("sample.csv", csvMime + " "), "DOCUMENT_INVALID");
        Assert.Equal(DocumentFilePolicy.Csv, Value(DocumentFilePolicy.ValidateMetadata("sample.csv", "text/csv; charset=utf-8")));
        AssertFailure(DocumentFilePolicy.ValidateMetadata("sample.pdf", "application/pdf; charset=utf-8"), "DOCUMENT_INVALID");
    }

    [Theory]
    [InlineData("reports/sample.pdf")]
    [InlineData(@"reports\sample.pdf")]
    public void FileNameMustBeAnIndividualNameNotDirectoryPath(string name)
    {
        AssertFailure(DocumentFilePolicy.ValidateMetadata(name, DocumentFilePolicy.Pdf), "DOCUMENT_INVALID");
    }

    private static T Value<T>(Result<T> result)
    {
        Assert.True(result.TryGetValue(out var value));
        return value!;
    }

    private static void AssertFailure<T>(Result<T> result, string code)
    {
        Assert.True(result.TryGetError(out var error));
        Assert.Equal(code, error.Code);
    }
}
