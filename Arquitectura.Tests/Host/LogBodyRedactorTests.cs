using System.Text.Json;
using Arquitectura.Host.Web.Middleware;
using FluentAssertions;
using Xunit;

namespace Arquitectura.Tests.Host;

public class LogBodyRedactorTests
{
    private const string SecretValue = "value-that-must-not-appear";

    [Fact]
    public void Redact_OnLoginBody_MasksThePasswordMemberAndKeepsEmail()
    {
        var body = """{"email":"user@example.com","password":"value-that-must-not-appear"}""";

        var redacted = LogBodyRedactor.Redact(body);

        redacted.Should().Contain("user@example.com");
        redacted.Should().Contain(LogBodyRedactor.RedactedValue);
        redacted.Should().NotContain(SecretValue);
    }

    [Fact]
    public void Redact_OnTokenResponse_MasksEveryTokenShape()
    {
        var body = """
                   {
                     "accessToken": "header.payload.signature",
                     "refreshToken": "refresh-value",
                     "user": { "email": "user@example.com" }
                   }
                   """;

        var redacted = LogBodyRedactor.Redact(body);

        redacted.Should().NotContain("header.payload.signature");
        redacted.Should().NotContain("refresh-value");
        redacted.Should().Contain("user@example.com");
    }

    [Fact]
    public void Redact_InsideArraysAndNestedObjects_MasksTheMemberNameNotThePosition()
    {
        var body = """{"items":[{"name":"a","secret":"s1"},{"name":"b","token":"t2"}]}""";

        var redacted = LogBodyRedactor.Redact(body);

        redacted.Should().Contain("\"name\":\"a\"");
        redacted.Should().Contain("\"name\":\"b\"");
        redacted.Should().NotContain("s1");
        redacted.Should().NotContain("t2");
    }

    [Theory]
    [InlineData("access_token")]
    [InlineData("refresh-token")]
    [InlineData("id_token")]
    [InlineData("X-API-Key")]
    [InlineData("client_secret")]
    [InlineData("password_hash")]
    [InlineData("refresh_token_hash")]
    [InlineData("connection_string")]
    [InlineData("private-key")]
    [InlineData("credentials")]
    public void Redact_CommonCredentialAliases_AreMasked(string member)
    {
        var marker = Guid.NewGuid().ToString("N");
        var body = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            [member] = marker,
            ["description"] = "ordinary fixture"
        });

        var redacted = LogBodyRedactor.Redact(body);

        Assert.False(redacted.Contains(marker, StringComparison.Ordinal), "Credential alias was not redacted.");
        redacted.Should().Contain(LogBodyRedactor.RedactedValue).And.Contain("ordinary fixture");
    }

    [Fact]
    public void Redact_OnNonJsonBody_ReturnsThePlaceholderWithoutEchoingIt()
    {
        const string body = "<html><body>submitted form</body></html>";

        var redacted = LogBodyRedactor.Redact(body);

        redacted.Should().Be(LogBodyRedactor.NonJsonPlaceholder);
        redacted.Should().NotContain("submitted form");
    }

    [Fact]
    public void Redact_OnEmptyBody_ReturnsEmpty()
    {
        LogBodyRedactor.Redact(null).Should().BeEmpty();
        LogBodyRedactor.Redact("   ").Should().BeEmpty();
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(1001)]
    public void Redact_TruncatesOnlyBeyondLimitAfterMaskingCredentials(int length)
    {
        var marker = Guid.NewGuid().ToString("N");
        var overhead = JsonSerializer.Serialize(new { password = "***", description = "" }).Length;
        var description = new string('x', length - overhead);
        var body = JsonSerializer.Serialize(new { password = marker, description });
        var masked = JsonSerializer.Serialize(new { password = "***", description });
        masked.Length.Should().Be(length);

        var redacted = LogBodyRedactor.Redact(body);

        redacted.Should().Be(length == 1000 ? masked : masked[..1000] + "... [truncated]");
        redacted.Should().NotContain(marker);
    }
}
