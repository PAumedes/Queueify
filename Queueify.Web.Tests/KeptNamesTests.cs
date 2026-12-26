using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Queueify.Models;
using Queueify.Web.Services;
using Queueify.Web.Storage;
using Queueify.Web.Sync;
using Queueify.Web.Tests.Sync;

namespace Queueify.Web.Tests;

// The server's side of the names that outlived the rename to Batea: what is already stored on a server or in a
// browser, or was handed out to a PC, has to stay readable.
public sealed class KeptNamesTests
{
    [Fact]
    public void Stored_secrets_and_cookies_stay_readable()
    {
        using var app = new SyncFactory();

        Assert.Equal("Queueify", app.Services.GetRequiredService<IOptions<DataProtectionOptions>>().Value.ApplicationDiscriminator);

        var stores = app.Services.GetRequiredService<UserStores>();
        stores.SaveSettings("u1", new AppSettings { SpotifyClientSecret = "secret" });
        var protector = app.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("Queueify.UserSecrets.v1", "u1");
        Assert.Contains("secret", protector.Unprotect(File.ReadAllText(stores.FileOf("u1", "secrets.dat"))));
    }

    [Fact]
    public void Browser_names_and_tokens_stay()
    {
        Assert.Equal(("qlang", "qtheme", "qtz"), (Prefs.LanguageCookie, Prefs.ThemeCookie, Prefs.TimeZoneCookie));
        Assert.Equal("QueueifyToken", TokenAuthenticationHandler.Scheme);
    }

    [Theory]
    [InlineData("wwwroot/queueify.js", "window.queueify = {")]
    [InlineData("Components/Shared/QueueBrowser.razor", "\"q-sort\", \"q-covers\"")]
    [InlineData("Sync/PersonalAccessTokens.cs", "\"qw_\"")]
    [InlineData("Services/DataTransfer.cs", "Format = \"queueify-export\"")]
    public void The_old_name_stays_in_what_browsers_and_files_already_hold(string file, string text) =>
        Assert.Contains(text, File.ReadAllText(Path.Combine(RepoRoot(), "Queueify.Web", file)));

    private static string RepoRoot([CallerFilePath] string here = "") =>
        Path.GetDirectoryName(Path.GetDirectoryName(here))!;
}
