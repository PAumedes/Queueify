namespace Queueify.Services;

/// <summary>Stored instants as dates in a reader's time zone, for a front end that runs somewhere else.</summary>
public static class LocalDates
{
    /// <summary>
    /// Names Intl still reports although the zone database renamed them. Some Linux systems (Ubuntu 24.04 and the
    /// web server's Docker image among them) ship the old names in a separate package, so they are translated.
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
    public static TimeZoneInfo? Find(string? name)
    {
        if (name is not { Length: > 0 and <= 64 } || name.Split('/').Any(part => part.Length == 0)
            || !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '_' or '-' or '+')) return null;
        if (TimeZoneInfo.TryFindSystemTimeZoneById(name, out var zone)) return zone;
        return Renamed.TryGetValue(name, out var now) && TimeZoneInfo.TryFindSystemTimeZoneById(now, out zone) ? zone : null;
    }

    /// <summary>The wall-clock time in <paramref name="zone"/>. A time that does not say its kind is UTC.</summary>
    public static DateTime In(DateTime instant, TimeZoneInfo zone) => TimeZoneInfo.ConvertTimeFromUtc(
        instant.Kind == DateTimeKind.Local ? instant.ToUniversalTime() : DateTime.SpecifyKind(instant, DateTimeKind.Utc), zone);
}
