namespace Queueify.Web.Services;

/// <summary>
/// Server settings are read as <c>Batea:Name</c>, or as <c>Queueify:Name</c> (the app's earlier name) when that one
/// isn't set, so a server configured before the rename keeps working untouched. The name wins over the source:
/// Batea in a file beats Queueify in the environment. So a default we ship (the Dockerfile's data folder) stays
/// under the old name, where the owner's setting can beat it whichever name they use.
/// </summary>
public static class ServerSettings
{
    /// <summary>The key to read <paramref name="name"/> from. A list comes wholly from one of the two names.</summary>
    public static string SettingKey(this IConfiguration config, string name)
    {
        var current = config.GetSection("Batea:" + name);
        // Empty counts as not set, for a list too: a compose file's ${VAR:-} gives that.
        return string.IsNullOrEmpty(current.Value) && current.GetChildren().All(item => string.IsNullOrEmpty(item.Value))
            ? "Queueify:" + name : current.Path;
    }
}
