using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.Sqlite;
using Queueify.Services;
using Queueify.Web.Data;
using Queueify.Web.Sync;

namespace Queueify.Web.Services;

/// <summary>
/// <c>reset-password &lt;email&gt;</c>: the way back in on a server that sends no mail. Whoever can run it on the server
/// already holds its data, so nothing reachable over HTTP changes. It prints a link to the reset page, never a password.
/// </summary>
public static class ResetPasswordCommand
{
    public const string Name = "reset-password";

    /// <summary>0 when a link was printed, 1 when the data or account cannot be used, 2 for a missing address.</summary>
    public static async Task<int> RunAsync(string[] args, TextWriter output, TextWriter error)
    {
        // A console has no browser to take the language from.
        using var language = Loc.Override(Loc.Resolve("system", CultureInfo.CurrentUICulture));
        if (args.Length < 2 || args[1].StartsWith('-'))
        {
            error.WriteLine(Loc.T("cli.reset.usage"));
            return 2;
        }
        var email = args[1].Trim();

        // Configured exactly like the server (files, environment, extra --Key=value arguments).
        var builder = WebApplication.CreateBuilder(args[2..]);
        builder.Logging.ClearProviders();
        var root = QueueifyStorageExtensions.DataRootOf(builder.Configuration, builder.Environment);
        // Unreadable files, a damaged database, a key ring of another OS user: an administrator needs the reason, not a stack trace.
        try { return await PrintLinkAsync(builder, root, email, output, error); }
        catch (Exception ex)
        {
            error.WriteLine(Loc.F("cli.reset.failed", root, ex.GetBaseException().Message));
            return 1;
        }
    }

    private static async Task<int> PrintLinkAsync(WebApplicationBuilder builder, string root, string email, TextWriter output, TextWriter error)
    {
        var database = new SqliteConnectionStringBuilder(QueueifyStorageExtensions.ConfiguredAccountConnection(builder.Configuration, root))
        {
            Mode = SqliteOpenMode.ReadWrite,
        };
        // Checked before anything is built: a wrong folder would get new keys, and a link the server cannot read.
        if (!File.Exists(database.DataSource) || !Directory.Exists(Path.Combine(root, "keys")))
        {
            error.WriteLine(Loc.F("cli.reset.no_data", root));
            return 1;
        }

        builder.Services.AddQueueifyAccounts(database.ConnectionString);
        builder.Services.AddQueueifySync();   // the server's Data Protection key ring and application name
        await using var app = builder.Build();
        await using var scope = app.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        if (await users.FindByEmailAsync(email) is not { } user)
        {
            error.WriteLine(Loc.F("cli.reset.no_account", email));
            return 1;
        }

        // Someone who forgot the password has often locked the account by trying.
        if (await users.GetLockoutEnabledAsync(user))
        {
            var unlocked = await users.SetLockoutEndDateAsync(user, null);
            if (unlocked.Succeeded) unlocked = await users.ResetAccessFailedCountAsync(user);
            if (!unlocked.Succeeded)
            {
                error.WriteLine(Loc.F("cli.reset.failed", root, string.Join(" ", unlocked.Errors.Select(e => e.Description))));
                return 1;
            }
        }

        // Encoded as ResetPassword.razor decodes it.
        var code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(await users.GeneratePasswordResetTokenAsync(user)));
        var address = PublicUrl.Of(builder.Configuration);
        output.WriteLine(Loc.F("cli.reset.folder", root));
        output.WriteLine(Loc.F("cli.reset.open", email));
        output.WriteLine($"{address}/Account/ResetPassword?code={code}");
        if (address is null) output.WriteLine(Loc.T("cli.reset.add_address"));
        output.WriteLine(Loc.T("cli.reset.signs_out"));
        if (await users.GetTwoFactorEnabledAsync(user)) output.WriteLine(Loc.T("cli.reset.two_factor"));
        return 0;
    }
}
