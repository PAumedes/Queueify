using Queueify.Services;

namespace Queueify.Web.Services;

/// <summary>
/// The time zone this circuit (or request) shows dates in: the browser's, or the server's until it is known.
/// Only what is shown changes; stored, synced and exported times stay as they are.
/// </summary>
public sealed class BrowserZone
{
    public TimeZoneInfo Value { get; private set; } = TimeZoneInfo.Local;

    /// <summary>False while <see cref="Value"/> is only the server's zone, for a page that has to say which it shows.</summary>
    public bool FromBrowser { get; private set; }

    /// <summary>The name the browser sent, which is not to be trusted: see <see cref="LocalDates.Find(string?)"/>.</summary>
    public void Use(string? name)
    {
        var found = LocalDates.Find(name);
        FromBrowser = found is not null;
        Value = found ?? TimeZoneInfo.Local;
    }

    public DateTime Show(DateTime instant) => LocalDates.In(instant, Value);
}
