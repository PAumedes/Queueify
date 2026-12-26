using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Queueify.Web.Services;
using Queueify.Web.Tests.Sync;

namespace Queueify.Web.Tests;

// Server settings are Batea:…, and Queueify:… (the app's earlier name) still works.
public sealed class ServerSettingsTests
{
    private static IConfigurationBuilder Layer(IConfigurationBuilder builder, params (string Key, string Value)[] settings) =>
        builder.AddInMemoryCollection(settings.ToDictionary(s => s.Key, s => (string?)s.Value));

    private static IConfiguration Config(params (string Key, string Value)[] settings) => Layer(new ConfigurationBuilder(), settings).Build();

    [Theory]
    [InlineData("old", null, "old")]
    [InlineData(null, "new", "new")]
    [InlineData("old", "new", "new")]
    [InlineData("old", "", "old")]    // set but empty, as a compose file's ${VAR:-} leaves it
    [InlineData(null, null, null)]
    public void A_setting_is_read_under_either_name(string? old, string? current, string? expected)
    {
        var settings = new List<(string, string)>();
        if (old != null) settings.Add(("Queueify:DataDir", old));
        if (current != null) settings.Add(("Batea:DataDir", current));
        var config = Config([.. settings]);

        Assert.Equal(expected, config[config.SettingKey("DataDir")]);
    }

    [Fact]
    public void A_list_comes_wholly_from_one_name()
    {
        var config = Config(("Queueify:Proxy:KnownProxies:0", "10.0.0.1"), ("Queueify:Proxy:KnownProxies:1", "10.0.0.2"),
            ("Batea:Proxy:KnownProxies:0", "10.0.0.9"), ("Queueify:Proxy:KnownNetworks:0", "10.1.0.0/16"),
            ("Batea:Proxy:KnownNetworks:0", ""));   // all empty: not set

        Assert.Equal(["10.0.0.9"], config.GetSection(config.SettingKey("Proxy:KnownProxies")).Get<string[]>()!);
        Assert.Equal(["10.1.0.0/16"], config.GetSection(config.SettingKey("Proxy:KnownNetworks")).Get<string[]>()!);
    }

    // The image sets a data folder itself. Under the new name it would beat the Queueify__DataDir of an existing
    // server, which would then open an empty folder.
    [Theory]
    [InlineData("Queueify:DataDir")]
    [InlineData("Batea:DataDir")]
    public void What_the_app_ships_never_beats_the_owners_folder(string usersName)
    {
        var builder = new ConfigurationBuilder();
        foreach (var file in new[] { "appsettings.json", "appsettings.Development.json" })
            builder.AddJsonFile(Path.Combine(RepoRoot(), "Queueify.Web", file));
        Layer(builder, [.. DockerfileSettings()]);
        Layer(builder, (usersName, Path.GetFullPath("/srv/queue")));

        Assert.Equal(Path.GetFullPath("/srv/queue"), QueueifyStorageExtensions.DataRootOf(builder.Build(), new Host()));
    }

    [Fact]
    public void The_image_still_keeps_its_data_in_the_volume()
    {
        var config = Config([.. DockerfileSettings()]);

        Assert.Equal("/data", config[config.SettingKey("DataDir")]);
    }

    [Fact]
    public async Task The_server_prefers_the_new_name()
    {
        using var app = new Renamed();
        var (_, token) = await app.NewUserAsync();

        var request = new Queueify.Services.SyncRequest(null, [], null);
        Assert.Equal(System.Net.HttpStatusCode.OK, (await app.SyncAsync(token, request)).Status);
        Assert.Equal(System.Net.HttpStatusCode.TooManyRequests, (await app.SyncAsync(token, request)).Status);
    }

    // SyncFactory sets the old name to 100000.
    private sealed class Renamed() : SyncFactory(new() { ["Batea:Sync:RequestsPerMinute"] = "1" });

    /// <summary>The Dockerfile's ENV lines, as the configuration reads environment variables.</summary>
    private static IEnumerable<(string, string)> DockerfileSettings() =>
        File.ReadAllText(Path.Combine(RepoRoot(), "Dockerfile")).Replace("\\\n", " ").Split('\n')
            .Where(line => line.StartsWith("ENV "))
            .SelectMany(line => line[4..].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Select(pair => pair.Split('=', 2))
            .Select(pair => (pair[0].Replace("__", ":"), pair[1]));

    private sealed class Host : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static string RepoRoot([CallerFilePath] string here = "") =>
        Path.GetDirectoryName(Path.GetDirectoryName(here))!;
}
