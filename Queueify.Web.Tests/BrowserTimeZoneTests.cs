using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Queueify.Models;
using Queueify.Services;
using Queueify.Web.Storage;
using Queueify.Web.Tests.Support;

namespace Queueify.Web.Tests;

/// <summary>Pages show dates in the time zone the browser names in its cookie, not in the server's.</summary>
public sealed class BrowserTimeZoneTests : IClassFixture<WebApplicationFactory<Program>>, IDisposable
{
    // Already next year only in zones 13 hours or more ahead, so no likely server shows the same date by chance.
    private static readonly DateTime NewYearInKiritimati = new(2026, 12, 31, 11, 0, 0, DateTimeKind.Utc);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "qw-zone-" + Guid.NewGuid().ToString("N"));
    private readonly WebApplicationFactory<Program> _factory;

    public BrowserTimeZoneTests(WebApplicationFactory<Program> factory) => _factory = ScratchHost.On(factory, _root);

    public void Dispose()
    {
        _factory.Dispose();
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private async Task<string> QueuePageAsync(string? zoneCookie)
    {
        var client = _factory.ClientFor("alice");
        client.DefaultRequestHeaders.Add("Cookie", "qlang=en" + (zoneCookie is null ? "" : "; qtz=" + zoneCookie));
        _factory.Services.GetRequiredService<UserStores>().QueueOf("alice")
            .Insert(new BacklogItem { Artist = "Spinetta", Album = "Artaud", AddedAt = NewYearInKiritimati });
        return await client.GetStringAsync("/", TestContext.Current.CancellationToken);
    }

    private static string AddedIn(TimeZoneInfo zone)
    {
        using var english = Loc.Override("en");
        return Loc.F("item.added_on", LocalDates.In(NewYearInKiritimati, zone));
    }

    [Theory]
    [InlineData("Pacific%2FKiritimati")]
    [InlineData("Pacific%2FEnderbury")]   // an old name, as browsers still report some
    public async Task The_date_is_the_browsers(string cookie)
    {
        var html = await QueuePageAsync(cookie);

        Assert.Contains("added 1 Jan 2027", html);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Mars%2FOlympus_Mons")]
    [InlineData("..%2F..%2F..%2Fetc%2Fpasswd")]
    public async Task Without_a_usable_zone_the_date_is_the_servers(string? cookie)
    {
        var html = await QueuePageAsync(cookie);

        Assert.Contains(AddedIn(TimeZoneInfo.Local), html);
    }

    [Fact]
    public async Task The_browser_is_asked_for_its_zone()
    {
        var script = await _factory.CreateClient().GetStringAsync("/queueify.js", TestContext.Current.CancellationToken);

        Assert.Contains("resolvedOptions().timeZone", script);
        Assert.Contains($"'{Services.Prefs.TimeZoneCookie}='", script);
    }
}
