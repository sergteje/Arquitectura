using System.Text.Json;
using FluentAssertions;
using Modules.Notifications.Contracts;
using Xunit;

namespace Arquitectura.Tests.Notifications;

public sealed class NotificationWireContractTests
{
    [Fact]
    public void PagePreservesBigIntStringsAndItemOrderInJson()
    {
        var time = new DateTimeOffset(2027, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var first = new OrganizationNotificationDto("9007199254740993", "9007199254740995", "first", time, false);
        var second = new OrganizationNotificationDto("9007199254740992", "9007199254740994", "second", time.AddMinutes(-1), true);
        var page = new OrganizationNotificationPageDto([first, second], "9007199254740991", "9007199254740996");

        var json = JsonSerializer.SerializeToElement(page, JsonSerializerOptions.Web);

        json.GetProperty("unreadCount").GetString().Should().Be("9007199254740996");
        json.GetProperty("nextBeforeId").GetString().Should().Be("9007199254740991");
        var items = json.GetProperty("items");
        items.GetArrayLength().Should().Be(2);
        items[0].GetProperty("notificationId").GetString().Should().Be(first.NotificationId);
        items[0].GetProperty("requestId").GetString().Should().Be(first.RequestId);
        items[0].GetProperty("kindCode").GetString().Should().Be("first");
        items[0].GetProperty("occurredAtUtc").GetDateTimeOffset().Should().Be(time);
        items[0].GetProperty("isRead").GetBoolean().Should().BeFalse();
        items[1].GetProperty("notificationId").GetString().Should().Be(second.NotificationId);
        items[1].GetProperty("requestId").GetString().Should().Be(second.RequestId);
        items[1].GetProperty("isRead").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public void LastPageAndReadStateCopyPreserveRecordValues()
    {
        var original = new OrganizationNotificationDto("101", "202", "fixture", DateTimeOffset.UnixEpoch, false);
        var read = original with { IsRead = true };
        var page = new OrganizationNotificationPageDto([read], null, "0");

        original.IsRead.Should().BeFalse();
        read.Should().Be(new OrganizationNotificationDto("101", "202", "fixture", DateTimeOffset.UnixEpoch, true));
        page.Items.Should().Equal(read);
        page.NextBeforeId.Should().BeNull();
        page.UnreadCount.Should().Be("0");
        var json = JsonSerializer.SerializeToElement(page, JsonSerializerOptions.Web);
        json.GetProperty("nextBeforeId").ValueKind.Should().Be(JsonValueKind.Null);
    }
}
