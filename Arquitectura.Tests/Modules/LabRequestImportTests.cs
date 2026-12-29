using System.Security.Cryptography;
using System.IO.Compression;
using System.Text;
using BuildingBlocks.Abstractions.Documents;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Identity;
using FluentAssertions;
using Modules.LabRequests.Errors;
using Modules.LabRequests.Importing;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Infrastructure.Importing;
using Moq;
using ResulTus;
using ResulTus.Testing;
using SpreadCheetah;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class LabRequestImportTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private const long Organization = 9007199254740993L;
    private const int ActorId = 42;
    private static readonly Guid Document = Guid.NewGuid();
    private const string XlsxType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    [Fact]
    public async Task Csv_MapsNeutralTypedRowsWarningsAndVerifiedHash()
    {
        using var stream = Csv("Subject,Notes,Line\r\n  Neutral  ,,\"=literal\"\r\nSecond,\"a, b\",Line two");
        var hash = Convert.ToHexString(SHA256.HashData(stream.ToArray()));
        var reader = Reader(stream, "text/csv");
        var snapshot = (await reader.ReadAsync(Organization, Document, Token)).ShouldSucceed();

        snapshot.Sha256Hex.Should().Be(hash);
        snapshot.HasErrors.Should().BeFalse();
        snapshot.Rows.Should().HaveCount(2);
        var first = snapshot.Rows[0];
        first.RowNumber.Should().Be(2);
        first.Worksheet.Should().BeNull();
        first.Subject.Should().Be("Neutral");
        first.Notes.Should().BeNull();
        first.Line.Should().Be("=literal");
        first.Issues.Select(x => x.Code).Should().Equal("IMPORT_WHITESPACE_NORMALIZED", "IMPORT_FORMULA_LIKE_LITERAL");
        first.Issues.Should().OnlyContain(x => x.Severity == "warning");
        snapshot.Rows[1].Notes.Should().Be("a, b");
        stream.CanRead.Should().BeFalse();
    }

    [Fact]
    public async Task InvalidRowsHaveFeedbackAndCannotBeMistakenForAValidSnapshot()
    {
        using var stream = Csv("Subject,Notes,Line\n,notes,Valid\nRagged\nExtra,notes,line,extra\nLong,," + new string('x', 201));
        var snapshot = (await Reader(stream, "text/csv").ReadAsync(Organization, Document, Token)).ShouldSucceed();

        snapshot.HasErrors.Should().BeTrue();
        snapshot.Rows.SelectMany(row => row.Issues.Select(issue => issue.Code)).Should().Equal(
            "IMPORT_TEXT_REQUIRED", "IMPORT_COLUMN_COUNT", "IMPORT_COLUMN_COUNT", "IMPORT_TEXT_LENGTH");
        snapshot.Rows[^1].Line.Should().BeNull();
        snapshot.Rows.Should().OnlyContain(row => row.Issues.Any(issue => issue.Severity == "error"));
    }

    [Theory]
    [InlineData("Wrong,Notes,Line\nA,,B", "LAB_IMPORT_TEMPLATE_INVALID")]
    [InlineData("Subject,Notes,Line", "LAB_IMPORT_EMPTY")]
    [InlineData("Subject,Notes,Line\nValid,,One\n\"unterminated", "IMPORT_CSV_MALFORMED")]
    public async Task FileLevelFailureReturnsNoSnapshotEvenAfterValidRows(string content, string code)
    {
        using var stream = Csv(content);
        (await Reader(stream, "text/csv").ReadAsync(Organization, Document, Token)).ShouldFail().Code.Should().Be(code);
        stream.CanRead.Should().BeFalse();
    }

    [Fact]
    public async Task LimitsAreTerminalAndPdfIsNotAnImportSource()
    {
        using var full = Csv("Subject,Notes,Line\n" + string.Concat(Enumerable.Repeat("Request,,Line\n", 500)));
        var accepted = (await Reader(full, "text/csv").ReadAsync(Organization, Document, Token)).ShouldSucceed();
        accepted.Rows.Should().HaveCount(500);
        accepted.Rows[^1].RowNumber.Should().Be(501);
        accepted.HasErrors.Should().BeFalse();

        var wideRow = string.Join(",", Enumerable.Repeat("Text", 16)) + "\n";
        using var wide = Csv("Subject,Notes,Line\n" + string.Concat(Enumerable.Repeat(wideRow, 500)));
        var feedback = (await Reader(wide, "text/csv").ReadAsync(Organization, Document, Token)).ShouldSucceed();
        feedback.Rows.Should().HaveCount(500);
        feedback.Rows.Should().OnlyContain(row => row.Issues.Count == 1 && row.Issues[0].Code == "IMPORT_COLUMN_COUNT");

        using var over = Csv("Subject,Notes,Line\n" + string.Concat(Enumerable.Repeat("Request,,Line\n", 501)));
        (await Reader(over, "text/csv").ReadAsync(Organization, Document, Token)).ShouldFail().Code.Should().Be("IMPORT_LIMIT_EXCEEDED");
        using var pdf = Csv("not a supported import");
        (await Reader(pdf, "application/pdf").ReadAsync(Organization, Document, Token)).ShouldFail().Code.Should().Be("LAB_IMPORT_FILE_UNSUPPORTED");
        pdf.CanRead.Should().BeFalse();
    }

    [Fact]
    public async Task RealXlsxRequiresTextAndDoesNotSilentlyConvertNumericCells()
    {
        using var workbook = await Workbook(false, true);
        var snapshot = (await Reader(workbook, XlsxType).ReadAsync(Organization, Document, Token)).ShouldSucceed();
        snapshot.Rows.Should().ContainSingle();
        var row = snapshot.Rows[0];
        row.Worksheet.Should().Be("Requests");
        row.Subject.Should().Be("001");
        row.Line.Should().BeNull();
        row.Issues.Should().ContainSingle(issue => issue.Code == "IMPORT_TEXT_TYPE" && issue.Field == "line");
        snapshot.HasErrors.Should().BeTrue();

        using var valid = await Workbook(false, false);
        var good = (await Reader(valid, XlsxType).ReadAsync(Organization, Document, Token)).ShouldSucceed();
        good.Rows[0].Line.Should().Be("002");
        good.HasErrors.Should().BeFalse();
    }

    [Fact]
    public async Task AdditionalWorksheetRejectsTheEntireFile()
    {
        using var workbook = await Workbook(true, false);
        (await Reader(workbook, XlsxType).ReadAsync(Organization, Document, Token)).ShouldFail().Code.Should().Be("LAB_IMPORT_TEMPLATE_INVALID");
    }

    [Fact]
    public async Task InvalidWorkbookSheetNameCannotAmplifyPreviewMetadata()
    {
        using var workbook = await Workbook(false, false);
        using (var zip = new ZipArchive(workbook, ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = zip.GetEntry("xl/workbook.xml")!;
            string xml;
            using (var reader = new StreamReader(entry.Open()))
                xml = await reader.ReadToEndAsync(Token);
            entry.Delete();
            using var writer = new StreamWriter(zip.CreateEntry("xl/workbook.xml").Open());
            await writer.WriteAsync(xml.Replace("name=\"Requests\"", "name=\"" + new string('x', 32) + "\"", StringComparison.Ordinal).AsMemory(), Token);
        }
        workbook.Position = 0;
        (await Reader(workbook, XlsxType).ReadAsync(Organization, Document, Token)).ShouldFail().Code.Should().Be("LAB_IMPORT_TEMPLATE_INVALID");
    }

    [Theory]
    [InlineData(0L,"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData(10485761L,"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData(20L,"bad")]
    [InlineData(20L,"GGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGG")]
    public async Task InvalidAuthorizedSourceMetadataFailsAndDisposesStream(long size,string sha)
    {
        using var stream=Csv("Subject,Notes,Line\nA,,B");
        var documents=new Mock<IAuthorizedDocumentReader>(MockBehavior.Strict);
        documents.Setup(x=>x.OpenAsync(Organization,Document,Token)).ReturnsAsync(
            Result<AuthorizedDocumentContent>.Success(new(stream,"fixture.csv","text/csv",size,sha,DateTimeOffset.UtcNow.AddHours(1))));
        (await new LabRequestImportReader(documents.Object).ReadAsync(Organization,Document,Token)).ShouldFail()
            .Code.Should().Be("LAB_IMPORT_SNAPSHOT_INVALID");
        stream.CanRead.Should().BeFalse();
    }

    [Fact]
    public async Task OptionalWhitespaceNormalizesWithWarningAndRequiredWhitespaceIsError()
    {
        using var stream=Csv("Subject,Notes,Line\nA,  ,B\n  ,Notes,Line");
        var snapshot=(await Reader(stream,"text/csv").ReadAsync(Organization,Document,Token)).ShouldSucceed();
        snapshot.Rows[0].Notes.Should().BeNull();
        snapshot.Rows[0].Issues.Should().Contain(issue=>issue.Code=="IMPORT_WHITESPACE_NORMALIZED"&&issue.Field=="notes"&&issue.Severity=="warning");
        snapshot.Rows[1].Issues.Should().Contain(issue=>issue.Code=="IMPORT_TEXT_REQUIRED"&&issue.Field=="subject");
    }

    [Fact]
    public async Task AuthorizedSourceFailureAndCancellationAreNotSwallowed()
    {
        var documents = new Mock<IAuthorizedDocumentReader>(MockBehavior.Strict);
        documents.Setup(x => x.OpenAsync(Organization, Document, Token))
            .ReturnsAsync(Result<AuthorizedDocumentContent>.Failure(LabRequestImportErrors.NotAvailable()));
        (await new LabRequestImportReader(documents.Object).ReadAsync(Organization, Document, Token))
            .ShouldFail().Code.Should().Be("LAB_IMPORT_NOT_AVAILABLE");

        using var stream = Csv("Subject,Notes,Line\nA,,B");
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var source = new Mock<IAuthorizedDocumentReader>(MockBehavior.Strict);
        source.Setup(x => x.OpenAsync(Organization, Document, cancellation.Token))
            .ReturnsAsync(Source(stream, "text/csv"));
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new LabRequestImportReader(source.Object).ReadAsync(Organization, Document, cancellation.Token));
        stream.CanRead.Should().BeFalse();
    }

    [Fact]
    public async Task SourceFailureAndUnsupportedTypeWinOverCallerCancellationAndOwnedStreamIsDisposed()
    {
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Token);
        caller.Cancel();
        using var stream = Csv("not a supported import");
        var documents = new Mock<IAuthorizedDocumentReader>(MockBehavior.Strict);
        var original = LabRequestImportErrors.NotAvailable();
        documents.SetupSequence(x => x.OpenAsync(Organization, Document, caller.Token))
            .ReturnsAsync(Result<AuthorizedDocumentContent>.Failure(original))
            .ReturnsAsync(Source(stream, "application/pdf"));
        var reader = new LabRequestImportReader(documents.Object);

        (await reader.ReadAsync(Organization, Document, caller.Token)).ShouldFail().Should().Be(original);
        (await reader.ReadAsync(Organization, Document, caller.Token)).ShouldFail().Code.Should().Be("LAB_IMPORT_FILE_UNSUPPORTED");
        stream.CanRead.Should().BeFalse();
        documents.Verify(x => x.OpenAsync(Organization, Document, caller.Token), Times.Exactly(2));
        documents.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(false, 42, 17, "AUTH_REQUIRED")]
    [InlineData(true, null, 17, "AUTH_REQUIRED")]
    [InlineData(true, 0, 17, "AUTH_REQUIRED")]
    [InlineData(true, 42, 0, "ORGANIZATION_SCOPE_REQUIRED")]
    public async Task ActorAndScopeMustBeValidBeforeAnyDependency(bool authenticated, int? actor, long organization, string error)
    {
        var access = new Mock<IOrganizationPermissionAccess>(MockBehavior.Strict);
        var reader = new Mock<ILabRequestImportReader>(MockBehavior.Strict);
        var repository = new Mock<ILabRequestImportRepository>(MockBehavior.Strict);
        var service = new LabRequestImportService(User(authenticated, actor), access.Object, reader.Object, repository.Object,new(true));

        (await service.PreviewAsync(new(organization, Document), Token)).ShouldFail().Code.Should().Be(error);
        (await service.CommitAsync(new(organization, Document), Token)).ShouldFail().Code.Should().Be(error);
        access.VerifyNoOtherCalls();
        reader.VerifyNoOtherCalls();
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task EmptyGuidAndDeniedPermissionNeverParseOrStage()
    {
        var access = new Mock<IOrganizationPermissionAccess>(MockBehavior.Strict);
        access.Setup(x => x.RequireAsync(Organization, OrganizationPermissionCodes.ReadRequests, Token))
            .ReturnsAsync(Result<long>.Success(Organization));
        access.Setup(x => x.RequireAsync(Organization, OrganizationPermissionCodes.WriteRequests, Token))
            .ReturnsAsync(Result<long>.Failure(LabRequestErrors.Forbidden()));
        var reader = new Mock<ILabRequestImportReader>(MockBehavior.Strict);
        var repository = new Mock<ILabRequestImportRepository>(MockBehavior.Strict);
        var service = new LabRequestImportService(User(true, ActorId), access.Object, reader.Object, repository.Object,new(true));

        (await service.PreviewAsync(new(Organization, Guid.Empty), Token)).ShouldFail().Code.Should().Be("LAB_REQUEST_INVALID");
        (await service.CommitAsync(new(Organization, Guid.Empty), Token)).ShouldFail().Code.Should().Be("LAB_REQUEST_INVALID");
        (await service.PreviewAsync(new(Organization, Document), Token)).ShouldFail().Code.Should().Be("ORGANIZATION_FORBIDDEN");
        reader.VerifyNoOtherCalls();
        repository.VerifyNoOtherCalls();
        access.VerifyAll();
    }

    [Fact]
    public async Task MissingDocumentDependencyAndDisabledServiceAreExpectedUnavailable()
    {
        (await new LabRequestImportReader().ReadAsync(Organization,Document,Token)).ShouldFail()
            .Code.Should().Be("LAB_IMPORT_NOT_AVAILABLE");
        var access=new Mock<IOrganizationPermissionAccess>(MockBehavior.Strict);
        var reader=new Mock<ILabRequestImportReader>(MockBehavior.Strict);
        var repository=new Mock<ILabRequestImportRepository>(MockBehavior.Strict);
        var service=new LabRequestImportService(User(true,ActorId),access.Object,reader.Object,repository.Object,new(false));
        (await service.PreviewAsync(new(Organization,Document),Token)).ShouldFail().Code.Should().Be("LAB_IMPORT_NOT_AVAILABLE");
        (await service.CommitAsync(new(Organization,Document),Token)).ShouldFail().Code.Should().Be("LAB_IMPORT_NOT_AVAILABLE");
        access.VerifyNoOtherCalls();reader.VerifyNoOtherCalls();repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task NotesDenialWithReadAndWriteNeverParsesOrStages()
    {
        var access = new Mock<IOrganizationPermissionAccess>(MockBehavior.Strict);
        access.Setup(x => x.RequireAsync(Organization, OrganizationPermissionCodes.ReadRequests, Token))
            .ReturnsAsync(Result<long>.Success(Organization));
        access.Setup(x => x.RequireAsync(Organization, OrganizationPermissionCodes.WriteRequests, Token))
            .ReturnsAsync(Result<long>.Success(Organization));
        access.Setup(x => x.RequireAsync(Organization, OrganizationPermissionCodes.ReadRequestNotes, Token))
            .ReturnsAsync(Result<long>.Failure(LabRequestErrors.Forbidden()));
        var reader = new Mock<ILabRequestImportReader>(MockBehavior.Strict);
        var repository = new Mock<ILabRequestImportRepository>(MockBehavior.Strict);
        var service = new LabRequestImportService(User(true, ActorId), access.Object, reader.Object, repository.Object,new(true));
        (await service.PreviewAsync(new(Organization, Document), Token)).ShouldFail().Code.Should().Be("ORGANIZATION_FORBIDDEN");
        reader.VerifyNoOtherCalls();
        repository.VerifyNoOtherCalls();
        access.VerifyAll();
    }

    [Fact]
    public async Task ReadDenialAndTerminalFileFailureNeverStage()
    {
        var access = new Mock<IOrganizationPermissionAccess>(MockBehavior.Strict);
        access.SetupSequence(x => x.RequireAsync(Organization, OrganizationPermissionCodes.ReadRequests, Token))
            .ReturnsAsync(Result<long>.Failure(LabRequestErrors.OrganizationNotAvailable()))
            .ReturnsAsync(Result<long>.Success(Organization));
        access.Setup(x => x.RequireAsync(Organization, OrganizationPermissionCodes.WriteRequests, Token))
            .ReturnsAsync(Result<long>.Success(Organization));
        access.Setup(x => x.RequireAsync(Organization, OrganizationPermissionCodes.ReadRequestNotes, Token))
            .ReturnsAsync(Result<long>.Success(Organization));
        var reader = new Mock<ILabRequestImportReader>(MockBehavior.Strict);
        reader.Setup(x => x.ReadAsync(Organization, Document, Token))
            .ReturnsAsync(Result<LabRequestImportSnapshot>.Failure(ImportErrors.MalformedCsv()));
        var repository = new Mock<ILabRequestImportRepository>(MockBehavior.Strict);
        repository.Setup(x=>x.CheckEnabledAsync(ActorId,Organization,Token)).ReturnsAsync(Result<bool>.Success(true));
        var service = new LabRequestImportService(User(true, ActorId), access.Object, reader.Object, repository.Object,new(true));

        (await service.PreviewAsync(new(Organization, Document), Token)).ShouldFail().Code.Should().Be("ORGANIZATION_NOT_FOUND");
        (await service.PreviewAsync(new(Organization, Document), Token)).ShouldFail().Code.Should().Be("IMPORT_CSV_MALFORMED");
        repository.Verify(x=>x.CheckEnabledAsync(ActorId,Organization,Token),Times.Once);
        repository.VerifyNoOtherCalls();
        access.VerifyAll();
        reader.VerifyAll();
    }

    [Fact]
    public async Task HandlersPreserveActorScopeAndImmutablePreviewReceipt()
    {
        var access = Allowed();
        var reader = new Mock<ILabRequestImportReader>(MockBehavior.Strict);
        var snapshot = new LabRequestImportSnapshot(new string('A', 64),
            [new(2, null, "Subject", null, "Line", [])]);
        var preview = new LabRequestImportPreview(Document, snapshot.Sha256Hex, DateTimeOffset.UtcNow.AddHours(1),
            snapshot.Rows, true, null, null);
        var receipt = new LabRequestImportReceipt(Document, 1, DateTimeOffset.UtcNow);
        reader.Setup(x => x.ReadAsync(Organization, Document, Token)).ReturnsAsync(Result<LabRequestImportSnapshot>.Success(snapshot));
        var repository = new Mock<ILabRequestImportRepository>(MockBehavior.Strict);
        repository.Setup(x=>x.CheckEnabledAsync(ActorId,Organization,Token)).ReturnsAsync(Result<bool>.Success(true));
        repository.Setup(x => x.StorePreviewAsync(ActorId, Organization, Document, snapshot, Token))
            .ReturnsAsync(Result<LabRequestImportPreview>.Success(preview));
        repository.SetupSequence(x => x.CommitAsync(ActorId, Organization, Document, Token))
            .ReturnsAsync(Result<LabRequestImportReceipt>.Success(receipt))
            .ReturnsAsync(Result<LabRequestImportReceipt>.Failure(LabRequestImportErrors.NotCommittable()));
        var service = new LabRequestImportService(User(true, ActorId), access.Object, reader.Object, repository.Object,new(true));

        (await new PreviewLabRequestImportHandler(service).Handle(new(Organization, Document), Token))
            .ShouldSucceed().Should().BeSameAs(preview);
        (await new CommitLabRequestImportHandler(service).Handle(new(Organization, Document), Token))
            .ShouldSucceed().Should().BeSameAs(receipt);
        (await new CommitLabRequestImportHandler(service).Handle(new(Organization, Document), Token))
            .ShouldFail().Error.Code.Should().Be("LAB_IMPORT_NOT_COMMITTABLE");
        reader.VerifyAll();
        repository.VerifyAll();
        access.VerifyAll();
    }

    [Fact]
    public async Task ResulTusNullableSuccessCannotBecomeAnImportSnapshotOrSource()
    {
        var documents = new Mock<IAuthorizedDocumentReader>(MockBehavior.Strict);
        documents.Setup(x => x.OpenAsync(Organization, Document, Token))
            .ReturnsAsync(Result<AuthorizedDocumentContent>.Success(null!));
        (await new LabRequestImportReader(documents.Object).ReadAsync(Organization, Document, Token))
            .ShouldFail().Code.Should().Be("LAB_IMPORT_SNAPSHOT_INVALID");

        var access = Allowed();
        var reader = new Mock<ILabRequestImportReader>(MockBehavior.Strict);
        var repository = new Mock<ILabRequestImportRepository>(MockBehavior.Strict);
        repository.Setup(x=>x.CheckEnabledAsync(ActorId,Organization,Token)).ReturnsAsync(Result<bool>.Success(true));
        reader.Setup(x => x.ReadAsync(Organization, Document, Token))
            .ReturnsAsync(Result<LabRequestImportSnapshot>.Success(null!));
        var service = new LabRequestImportService(User(true, ActorId), access.Object, reader.Object, repository.Object,new(true));
        (await service.PreviewAsync(new(Organization, Document), Token)).ShouldFail().Code.Should().Be("LAB_IMPORT_SNAPSHOT_INVALID");
        repository.Verify(x=>x.CheckEnabledAsync(ActorId,Organization,Token),Times.Once);
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task EarlierPermissionFailureRemainsTheResultEvenWhenCallerCancelsDuringIt()
    {
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var access = new Mock<IOrganizationPermissionAccess>(MockBehavior.Strict);
        access.Setup(x => x.RequireAsync(Organization, OrganizationPermissionCodes.ReadRequests, caller.Token))
            .Returns(() =>
            {
                caller.Cancel();
                return Task.FromResult(Result<long>.Failure(LabRequestErrors.Forbidden()));
            });
        var reader = new Mock<ILabRequestImportReader>(MockBehavior.Strict);
        var repository = new Mock<ILabRequestImportRepository>(MockBehavior.Strict);
        var service = new LabRequestImportService(User(true, ActorId), access.Object, reader.Object, repository.Object, new(true));

        (await service.PreviewAsync(new(Organization, Document), caller.Token)).ShouldFail().Code.Should().Be("ORGANIZATION_FORBIDDEN");
        access.VerifyAll();
        access.VerifyNoOtherCalls();
        reader.VerifyNoOtherCalls();
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CancellationAfterValidSnapshotDoesNotWritePreview()
    {
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var access = new Mock<IOrganizationPermissionAccess>(MockBehavior.Strict);
        foreach (var permission in new[] { OrganizationPermissionCodes.ReadRequests, OrganizationPermissionCodes.WriteRequests,
            OrganizationPermissionCodes.ReadRequestNotes })
            access.Setup(x => x.RequireAsync(Organization, permission, caller.Token)).ReturnsAsync(Result<long>.Success(Organization));
        var reader = new Mock<ILabRequestImportReader>(MockBehavior.Strict);
        var snapshot = new LabRequestImportSnapshot(new string('A', 64), [new(2, null, "Subject", null, "Line", [])]);
        reader.Setup(x => x.ReadAsync(Organization, Document, caller.Token)).Returns(() =>
        {
            caller.Cancel();
            return Task.FromResult(Result<LabRequestImportSnapshot>.Success(snapshot));
        });
        var repository = new Mock<ILabRequestImportRepository>(MockBehavior.Strict);
        repository.Setup(x=>x.CheckEnabledAsync(ActorId,Organization,caller.Token)).ReturnsAsync(Result<bool>.Success(true));
        var service = new LabRequestImportService(User(true, ActorId), access.Object, reader.Object, repository.Object, new(true));

        Func<Task> act = () => service.PreviewAsync(new(Organization, Document), caller.Token);
        await act.Should().ThrowAsync<OperationCanceledException>();
        access.VerifyAll();
        reader.VerifyAll();
        repository.Verify(x=>x.CheckEnabledAsync(ActorId,Organization,caller.Token),Times.Once);
        repository.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DisabledImportNeverOpensOrStagesSource(bool typedFailure)
    {
        var access=Allowed();
        var reader=new Mock<ILabRequestImportReader>(MockBehavior.Strict);
        var repository=new Mock<ILabRequestImportRepository>(MockBehavior.Strict);
        repository.Setup(x=>x.CheckEnabledAsync(ActorId,Organization,Token))
            .ReturnsAsync(typedFailure ? Result<bool>.Failure(LabRequestImportErrors.Disabled()) : Result<bool>.Success(false));
        var service=new LabRequestImportService(User(true,ActorId),access.Object,reader.Object,repository.Object,new(true));
        (await service.PreviewAsync(new(Organization,Document),Token)).ShouldFail().Code.Should().Be("LAB_IMPORT_DISABLED");
        reader.VerifyNoOtherCalls();
        repository.VerifyAll();
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public void MixedImportRowsRetainErrorsRegardlessOfOrder()
    {
        var valid = new LabRequestImportRow(2, null, "Subject", null, "Line", []);
        var invalid = new LabRequestImportRow(3, null, null, null, "Line",
            [new("IMPORT_TEXT_REQUIRED", "subject", "error")]);
        var hash = new string('A', 64);

        new LabRequestImportSnapshot(hash, [valid, invalid]).HasErrors.Should().BeTrue();
        new LabRequestImportSnapshot(hash, [invalid, valid]).HasErrors.Should().BeTrue();
        new LabRequestImportSnapshot(hash, [valid]).HasErrors.Should().BeFalse();
    }

    [Fact]
    public void PreviewValidatorRequiresPositiveOrganizationAndNonEmptyDocument()
    {
        var validator = new PreviewLabRequestImportValidator();
        validator.TestValidate(new PreviewLabRequestImportCommand(1, Document)).IsValid.Should().BeTrue();
        validator.TestValidate(new PreviewLabRequestImportCommand(0, Document))
            .ShouldHaveValidationErrorFor(x => x.OrganizationId);
        validator.TestValidate(new PreviewLabRequestImportCommand(-1, Document))
            .ShouldHaveValidationErrorFor(x => x.OrganizationId);
        validator.TestValidate(new PreviewLabRequestImportCommand(Organization, Guid.Empty))
            .ShouldHaveValidationErrorFor(x => x.DocumentId);
    }

    [Fact]
    public void CommitValidatorRequiresPositiveOrganizationAndNonEmptyPreview()
    {
        var validator = new CommitLabRequestImportValidator();
        validator.TestValidate(new CommitLabRequestImportCommand(1, Document)).IsValid.Should().BeTrue();
        validator.TestValidate(new CommitLabRequestImportCommand(0, Document))
            .ShouldHaveValidationErrorFor(x => x.OrganizationId);
        validator.TestValidate(new CommitLabRequestImportCommand(-1, Document))
            .ShouldHaveValidationErrorFor(x => x.OrganizationId);
        validator.TestValidate(new CommitLabRequestImportCommand(Organization, Guid.Empty))
            .ShouldHaveValidationErrorFor(x => x.PreviewId);
    }

    private static Mock<IOrganizationPermissionAccess> Allowed()
    {
        var access = new Mock<IOrganizationPermissionAccess>(MockBehavior.Strict);
        access.Setup(x => x.RequireAsync(Organization, OrganizationPermissionCodes.ReadRequests, Token))
            .ReturnsAsync(Result<long>.Success(Organization));
        access.Setup(x => x.RequireAsync(Organization, OrganizationPermissionCodes.WriteRequests, Token))
            .ReturnsAsync(Result<long>.Success(Organization));
        access.Setup(x => x.RequireAsync(Organization, OrganizationPermissionCodes.ReadRequestNotes, Token))
            .ReturnsAsync(Result<long>.Success(Organization));
        return access;
    }

    private static ICurrentUser User(bool authenticated, int? id)
    {
        var mock = new Mock<ICurrentUser>();
        mock.SetupGet(x => x.IsAuthenticated).Returns(authenticated);
        mock.SetupGet(x => x.UserId).Returns(id);
        return mock.Object;
    }

    private static Result<AuthorizedDocumentContent> Source(MemoryStream stream, string contentType) =>
        Result<AuthorizedDocumentContent>.Success(new(stream, "fixture", contentType, stream.Length,
            Convert.ToHexString(SHA256.HashData(stream.ToArray())), DateTimeOffset.UtcNow.AddHours(1)));

    private static LabRequestImportReader Reader(MemoryStream stream, string contentType)
    {
        var documents = new Mock<IAuthorizedDocumentReader>(MockBehavior.Strict);
        documents.Setup(x => x.OpenAsync(Organization, Document, Token)).ReturnsAsync(Source(stream, contentType));
        return new(documents.Object);
    }

    private static MemoryStream Csv(string content) => new(Encoding.UTF8.GetBytes(content));

    private static async Task<MemoryStream> Workbook(bool multipleSheets, bool numericLine)
    {
        var stream = new MemoryStream();
        await using (var workbook = await Spreadsheet.CreateNewAsync(stream,
            new SpreadCheetahOptions { WriteCellReferenceAttributes = true }, Token))
        {
            await workbook.StartWorksheetAsync("Requests", token: Token);
            await workbook.AddRowAsync(new Cell[] { new("Subject"), new("Notes"), new("Line") }, Token);
            await workbook.AddRowAsync(new Cell[] { new("001"), new((string?)null), numericLine ? new(2) : new("002") }, Token);
            if (multipleSheets)
            {
                await workbook.StartWorksheetAsync("Other", token: Token);
                await workbook.AddRowAsync(new Cell[] { new("Subject"), new("Notes"), new("Line") }, Token);
                await workbook.AddRowAsync(new Cell[] { new("Another"), new((string?)null), new("Line") }, Token);
            }
            await workbook.FinishAsync(Token);
        }
        stream.Position = 0;
        return stream;
    }
}
