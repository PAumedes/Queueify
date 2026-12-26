using System.Runtime.CompilerServices;
using Queueify.Services;

namespace Queueify.Tests;

// The app was Queueify before it was Batea. Saved data, taskbar pins, paired PCs and the updater of installed
// versions depend on these names, so they stay. Most live in code a unit test can't call, hence the reading.
public class KeptNamesTests
{
    [Theory]
    // The data folder and the unpacked app
    [InlineData("Queueify.Launcher/Program.cs", """Path.Combine(LocalAppData(), "Queueify", "app")""")]
    // 1.5.2 and 1.5.3, after updating, wait for a window of a process called "Queueify"
    [InlineData("Queueify.Launcher/Program.cs", """Path.Combine(folder, "Queueify.exe")""")]
    [InlineData("Queueify/Queueify.csproj", "<AssemblyName>Queueify</AssemblyName>")]
    [InlineData("Queueify/MainWindow.Updates.cs", """GetProcessesByName("Queueify")""")]
    [InlineData("tools/package.ps1", @"$out = 'dist\Queueify'")]
    [InlineData("tools/package.ps1", @"""$out\Queueify.exe""")]
    // Existing taskbar pins
    [InlineData("Queueify/TaskbarIdentity.cs", "\"PAumedes.Queueify\"")]
    // Environment variables people and tests already set
    [InlineData("Queueify.Launcher/Program.cs", "\"QUEUEIFY_EXE\"")]
    [InlineData("Queueify.Core/Services/AppData.cs", "GetEnvironmentVariable(\"QUEUEIFY_EXE\")")]
    [InlineData("Queueify/MainWindow.xaml.cs", "\"QUEUEIFY_UPDATE_SERVER\"")]
    [InlineData("Queueify.Core/Services/CloudSync.cs", "\"QUEUEIFY_FIRESTORE_EMULATOR\"")]
    public void The_old_name_stays_where_installed_copies_look_for_it(string file, string text) =>
        Assert.Contains(text, File.ReadAllText(Path.Combine(RepoRoot(), file)));

    // What Explorer and Task Manager show, on the download and on the app it unpacks.
    [Theory]
    [InlineData("Queueify/Queueify.csproj")]
    [InlineData("Queueify.Launcher/Queueify.Launcher.csproj")]
    public void Both_exes_call_themselves_Batea(string project)
    {
        var text = File.ReadAllText(Path.Combine(RepoRoot(), project));
        foreach (var property in new[] { "Product", "AssemblyTitle", "Company" })
            Assert.Contains($"<{property}>Batea</{property}>", text);
    }

    [Fact]
    public void The_queue_and_settings_keep_their_file_names()
    {
        Assert.Equal("queueify.db", Path.GetFileName(AppData.DatabasePath));
        Assert.Contains("\"settings.json\"", File.ReadAllText(Path.Combine(RepoRoot(), "Queueify.Core/Services/AppData.cs")));
        Assert.Contains("\"ui.json\"", File.ReadAllText(Path.Combine(RepoRoot(), "Queueify.Core/Services/AppData.cs")));
    }

    [Fact]
    public void Sync_codes_and_connect_texts_keep_their_prefixes()
    {
        Assert.Equal("queueify:demo:key", CloudSync.SyncCode(new() { CloudProjectId = "demo", CloudQueueKey = "key" }));
        Assert.StartsWith("queueify-web|", SyncConnect.Format("https://queue.example.org", "qw_token"));
    }

    private static string RepoRoot([CallerFilePath] string here = "") =>
        Path.GetDirectoryName(Path.GetDirectoryName(here))!;
}
