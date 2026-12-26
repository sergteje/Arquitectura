using System.Globalization;

namespace Modules.Notifications.Contracts;

public static class NotificationScopeId
{
    public static bool TryParse(string? value, out long id) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out id)
        && id > 0 && value == id.ToString(CultureInfo.InvariantCulture);
}
