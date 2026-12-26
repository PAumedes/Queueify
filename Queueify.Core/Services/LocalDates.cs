namespace Queueify.Services;

/// <summary>Stored instants as dates in a reader's time zone, for a front end that runs somewhere else.</summary>
public static class LocalDates
{
    /// <summary>
    /// The zone named by an IANA name such as a browser reports, or null. The name comes from outside and is a file
    /// path on Linux, so only the characters those names are made of get through: no dots, no leading or double slash.
    /// </summary>
    public static TimeZoneInfo? Find(string? name)
    {
        if (name is not { Length: > 0 and <= 64 } || name.Split('/').Any(part => part.Length == 0)
            || !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '_' or '-' or '+')) return null;
        return TimeZoneInfo.TryFindSystemTimeZoneById(name, out var zone) ? zone : null;
    }

    /// <summary>The wall-clock time in <paramref name="zone"/>. A time that does not say its kind is UTC.</summary>
    public static DateTime In(DateTime instant, TimeZoneInfo zone) => TimeZoneInfo.ConvertTimeFromUtc(
        instant.Kind == DateTimeKind.Local ? instant.ToUniversalTime() : DateTime.SpecifyKind(instant, DateTimeKind.Utc), zone);
}
