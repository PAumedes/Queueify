namespace Queueify.Services;

/// <summary>Stored instants as dates in a reader's time zone, for a front end that runs somewhere else.</summary>
public static class LocalDates
{
    /// <summary>
    /// Names Intl still reports although the zone database renamed them. Recent Debian and Ubuntu ship the old names
    /// in tzdata-legacy, which is not installed by default, so a server run without Docker may not know them (the
    /// Docker image does). ICU's Windows-id conversions cannot replace this list: they give back the old name or
    /// a different zone.
    /// </summary>
    private static readonly Dictionary<string, string> Renamed = new()
    {
        ["Africa/Asmera"] = "Africa/Asmara",
        ["America/Buenos_Aires"] = "America/Argentina/Buenos_Aires",
        ["America/Catamarca"] = "America/Argentina/Catamarca",
        ["America/Cordoba"] = "America/Argentina/Cordoba",
        ["America/Godthab"] = "America/Nuuk",
        ["America/Indianapolis"] = "America/Indiana/Indianapolis",
        ["America/Jujuy"] = "America/Argentina/Jujuy",
        ["America/Louisville"] = "America/Kentucky/Louisville",
        ["America/Mendoza"] = "America/Argentina/Mendoza",
        ["Asia/Calcutta"] = "Asia/Kolkata",
        ["Asia/Katmandu"] = "Asia/Kathmandu",
        ["Asia/Rangoon"] = "Asia/Yangon",
        ["Asia/Saigon"] = "Asia/Ho_Chi_Minh",
        ["Atlantic/Faeroe"] = "Atlantic/Faroe",
        ["Europe/Kiev"] = "Europe/Kyiv",
        ["Pacific/Enderbury"] = "Pacific/Kanton",
        ["Pacific/Ponape"] = "Pacific/Pohnpei",
        ["Pacific/Truk"] = "Pacific/Chuuk",
    };

    /// <summary>
    /// The zone named by an IANA name such as a browser reports, or null. The name comes from outside and is a file
    /// path on Linux, so only the characters those names are made of get through: no dots, no leading or double slash.
    /// </summary>
    public static TimeZoneInfo? Find(string? name) =>
        Find(name, id => TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone : null);

    /// <summary>
    /// <see cref="Find(string?)"/> with the system's lookup passed in, so the translation can be tested on a
    /// machine that still knows the old names.
    /// </summary>
    public static TimeZoneInfo? Find(string? name, Func<string, TimeZoneInfo?> system)
    {
        if (name is not { Length: > 0 and <= 64 } || name.Split('/').Any(part => part.Length == 0)
            || !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '_' or '-' or '+')) return null;
        return system(name) ?? (Renamed.TryGetValue(name, out var now) ? system(now) : null);
    }

    /// <summary>
    /// The instant as UTC, to compare or subtract: DateTime ignores the kind, and a queue holds local times
    /// beside UTC ones. A time that does not say its kind is UTC.
    /// </summary>
    public static DateTime Utc(DateTime instant) =>
        instant.Kind == DateTimeKind.Local ? instant.ToUniversalTime() : DateTime.SpecifyKind(instant, DateTimeKind.Utc);

    /// <summary>The wall-clock time in <paramref name="zone"/>.</summary>
    public static DateTime In(DateTime instant, TimeZoneInfo zone) => TimeZoneInfo.ConvertTimeFromUtc(Utc(instant), zone);
}
