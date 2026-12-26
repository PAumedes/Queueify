using Queueify.Services;

namespace Queueify.Web.Services;

/// <summary>
/// The time zone this circuit (or request) shows dates in: the browser's, or the server's until it is known.
/// Only what is shown changes; stored, synced and exported times stay as they are.
/// </summary>
public sealed class BrowserZone
{
    public TimeZoneInfo Value { get; private set; } = TimeZoneInfo.Local;

    /// <summary>The name the browser sent, which is not to be trusted: see <see cref="LocalDates.Find"/>.</summary>
    public void Use(string? name) => Value = LocalDates.Find(name) ?? TimeZoneInfo.Local;

    public DateTime Show(DateTime instant) => LocalDates.In(instant, Value);
}
