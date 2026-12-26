using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Queueify.Web.Data;

namespace Queueify.Web.Services;

public static class QueueifyStorageExtensions
{
    /// <summary>
    /// The data folder: <c>Batea:DataDir</c>, or "App_Data" beside the app. Holds one folder per user (their ids are
    /// GUIDs) plus "keys", "tessdata", the account database and the owner marker. The per-user stores and the Data
    /// Protection key ring are registered by <c>AddQueueifySync</c>. Backing up this one folder backs up everything.
    /// </summary>
    public static string DataRootOf(IConfiguration config, IHostEnvironment env) =>
        Path.GetFullPath(config[config.SettingKey("DataDir")] is { Length: > 0 } root ? root : Path.Combine(env.ContentRootPath, "App_Data"));

    /// <summary>
    /// The account database: <c>ConnectionStrings:DefaultConnection</c> when an administrator sets one, otherwise
    /// <c>identity.db</c> in the data folder, created on first run (nothing ships with the app).
    /// </summary>
    public static string AccountConnectionString(IConfiguration config, IHostEnvironment env)
    {
        var root = DataRootOf(config, env);
        if (config.GetConnectionString("DefaultConnection") is not { Length: > 0 }) Directory.CreateDirectory(root);
        return ConfiguredAccountConnection(config, root);
    }

    /// <summary>The same answer as <see cref="AccountConnectionString"/>, creating nothing.</summary>
    public static string ConfiguredAccountConnection(IConfiguration config, string root) =>
        config.GetConnectionString("DefaultConnection") is { Length: > 0 } configured ? configured : $"DataSource={Path.Combine(root, "identity.db")}";

    /// <summary>The account database and Identity, the same for the server and for its administrator commands.</summary>
    public static IServiceCollection AddQueueifyAccounts(this IServiceCollection services, string connectionString)
    {
        // A factory for component code (one short context per call), and a scoped context built from it for Identity.
        services.AddDbContextFactory<ApplicationDbContext>(options => options.UseSqlite(connectionString));
        services.AddScoped(sp => sp.GetRequiredService<IDbContextFactory<ApplicationDbContext>>().CreateDbContext());
        services.AddIdentityCore<ApplicationUser>(options => options.Stores.SchemaVersion = IdentitySchemaVersions.Version3)
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders();
        return services;
    }
}
