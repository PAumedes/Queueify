using Queueify.Models;
using Queueify.Services;

namespace Queueify.Tests;

/// <summary>Stored instants shown as the reader's own dates: the web server is rarely in the reader's time zone.</summary>
public class LocalDatesTests
{
    private static DateTime Utc(int year, int month, int day, int hour, int minute = 0) => new(year, month, day, hour, minute, 0, DateTimeKind.Utc);

    private static TimeZoneInfo Zone(string name) => LocalDates.Find(name)!;

    [Theory]
    [InlineData("America/Argentina/Buenos_Aires")]
    [InlineData("America/Port-au-Prince")]
    [InlineData("Etc/GMT+3")]
    [InlineData("UTC")]
    public void Find_KnowsTheNamesBrowsersGive(string name)
    {
        Assert.NotNull(LocalDates.Find(name));
    }

    // Browsers still report these; Linux systems without the legacy zone files know only their new names.
    // The system here is a stand-in that knows just the new one, so this holds on machines that know both.
    [Theory]
    [InlineData("Africa/Asmera", "Africa/Asmara")]
    [InlineData("America/Buenos_Aires", "America/Argentina/Buenos_Aires")]
    [InlineData("America/Catamarca", "America/Argentina/Catamarca")]
    [InlineData("America/Cordoba", "America/Argentina/Cordoba")]
    [InlineData("America/Godthab", "America/Nuuk")]
    [InlineData("America/Indianapolis", "America/Indiana/Indianapolis")]
    [InlineData("America/Jujuy", "America/Argentina/Jujuy")]
    [InlineData("America/Louisville", "America/Kentucky/Louisville")]
    [InlineData("America/Mendoza", "America/Argentina/Mendoza")]
    [InlineData("Asia/Calcutta", "Asia/Kolkata")]
    [InlineData("Asia/Katmandu", "Asia/Kathmandu")]
    [InlineData("Asia/Rangoon", "Asia/Yangon")]
    [InlineData("Asia/Saigon", "Asia/Ho_Chi_Minh")]
    [InlineData("Atlantic/Faeroe", "Atlantic/Faroe")]
    [InlineData("Europe/Kiev", "Europe/Kyiv")]
    [InlineData("Pacific/Enderbury", "Pacific/Kanton")]
    [InlineData("Pacific/Ponape", "Pacific/Pohnpei")]
    [InlineData("Pacific/Truk", "Pacific/Chuuk")]
    public void Find_TranslatesTheOldNamesBrowsersStillReport(string reported, string current)
    {
        Assert.Same(TimeZoneInfo.Utc, LocalDates.Find(reported, name => name == current ? TimeZoneInfo.Utc : null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Mars/Olympus_Mons")]
    [InlineData("../../../etc/passwd")]
    [InlineData("/etc/localtime")]
    [InlineData("America/../../etc/passwd")]
    [InlineData("America//Argentina")]
    [InlineData("Europe\\Madrid")]
    [InlineData("Europe/Madrid\n")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void Find_RefusesWhatIsNotAZoneName(string? name)
    {
        Assert.Null(LocalDates.Find(name));
    }

    [Theory]
    [InlineData(DateTimeKind.Utc)]
    [InlineData(DateTimeKind.Unspecified)]   // the account database forgets that its times are UTC
    public void In_ReadsStoredTimesAsUtc(DateTimeKind kind)
    {
        var stored = DateTime.SpecifyKind(new(2026, 10, 12, 1, 0, 0), kind);

        Assert.Equal(new DateTime(2026, 10, 11, 22, 0, 0), LocalDates.In(stored, Zone("America/Argentina/Buenos_Aires")));
    }

    [Fact]
    public void In_KeepsTheInstantOfATimeInTheServersZone()
    {
        var stored = Utc(2026, 10, 12, 1).ToLocalTime();

        Assert.Equal(new DateTime(2026, 10, 11, 22, 0, 0), LocalDates.In(stored, Zone("America/Argentina/Buenos_Aires")));
    }

    [Theory]
    [InlineData(1, 2, 4, 30, 1, 23)]   // winter, five hours behind
    [InlineData(7, 2, 4, 30, 2, 0)]    // summer, four hours behind
    public void In_FollowsDaylightSaving(int month, int day, int hour, int minute, int shownDay, int shownHour)
    {
        var shown = LocalDates.In(Utc(2026, month, day, hour, minute), Zone("America/New_York"));

        Assert.Equal(new DateTime(2026, month, shownDay, shownHour, 30, 0), shown);
    }

    [Theory]
    [InlineData(DateTimeKind.Utc)]
    [InlineData(DateTimeKind.Unspecified)]
    public void Utc_TakesATimeThatIsNotLocalAsAlreadyUtc(DateTimeKind kind)
    {
        var utc = LocalDates.Utc(DateTime.SpecifyKind(new(2026, 10, 12, 1, 0, 0), kind));

        Assert.Equal(Utc(2026, 10, 12, 1), utc);
        Assert.Equal(DateTimeKind.Utc, utc.Kind);
    }

    [Fact]
    public void Utc_ConvertsATimeInTheServersZone()
    {
        var utc = LocalDates.Utc(Utc(2026, 10, 12, 1).ToLocalTime());

        Assert.Equal(Utc(2026, 10, 12, 1), utc);
        Assert.Equal(DateTimeKind.Utc, utc.Kind);
    }

    [Fact]
    public void Subtitle_GivesTheReadersDate_AcrossTheNewYear()
    {
        using var english = Loc.Override("en");
        var zone = Zone("America/Argentina/Buenos_Aires");
        var item = new BacklogItem { Album = "x", AddedAt = Utc(2027, 1, 1, 1) };

        Assert.Equal("added 31 Dec 2026", item.SubtitleIn(zone));
        item.ListenedAt = Utc(2027, 1, 1, 4);
        Assert.Equal("listened 1 Jan 2027", item.SubtitleIn(zone));
    }

    [Fact]
    public void Subtitle_WithoutAZone_ShowsTheStoredTime_AsTheDesktopAlwaysHas()
    {
        using var english = Loc.Override("en");
        var item = new BacklogItem { Album = "x", AddedAt = Utc(2027, 1, 1, 1) };

        Assert.Equal("added 1 Jan 2027", item.Subtitle);
    }
}
