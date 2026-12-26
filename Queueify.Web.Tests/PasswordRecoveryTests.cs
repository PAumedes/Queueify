using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Queueify.Services;
using Queueify.Web.Data;
using Queueify.Web.Services;
using Queueify.Web.Sync;
using Queueify.Web.Tests.Sync;

namespace Queueify.Web.Tests;

/// <summary>Getting back into a server that sends no mail: the administrator command, and the account pages around it.</summary>
public sealed partial class PasswordRecoveryTests : IDisposable
{
    private const string Email = "owner@example.com";
    private const string OldPassword = "Passw0rd!x";
    private const string NewPassword = "N3w-passw0rd!";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "qw-reset-" + Guid.NewGuid().ToString("N"));
    private string DataDir => Path.Combine(_root, "data");
    private string Database => Path.Combine(_root, "app.db");
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private WebApplicationFactory<Program> Server() => new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
        Directory.CreateDirectory(_root);
        b.UseSetting("ConnectionStrings:DefaultConnection", $"DataSource={Database}");
        b.UseSetting("Queueify:DataDir", DataDir);
    });

    private static HttpClient Client(WebApplicationFactory<Program> f) =>
        f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") });

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex Token();

    [GeneratedRegex(@"/Account/ResetPassword\?code=[A-Za-z0-9_-]+")]
    private static partial Regex ResetLink();

    private static async Task<HttpResponseMessage> PostFormAsync(HttpClient client, string path, string form, params (string Name, string Value)[] fields)
    {
        var token = Token().Match(await client.GetStringAsync(path, Ct)).Groups[1].Value;
        var body = fields.ToDictionary(f => f.Name, f => f.Value);
        body["__RequestVerificationToken"] = token;
        body["_handler"] = form;
        return await client.PostAsync(path, new FormUrlEncodedContent(body), Ct);
    }

    private static async Task<HttpClient> OwnerAsync(WebApplicationFactory<Program> server)
    {
        var client = Client(server);
        var response = await PostFormAsync(client, "/Account/Register", "register",
            ("Input.Email", Email), ("Input.Password", OldPassword), ("Input.ConfirmPassword", OldPassword));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return client;
    }

    private static async Task<bool> SignsInAsync(WebApplicationFactory<Program> server, string email, string password)
    {
        var response = await PostFormAsync(Client(server), "/Account/Login", "login", ("Input.Email", email), ("Input.Password", password));
        return response.StatusCode == HttpStatusCode.Redirect && !response.Headers.Location!.ToString().Contains("Lockout");
    }

    private async Task<(int Exit, string Output, string Error)> RunAsync(params string[] args)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
        var output = new StringWriter();
        var error = new StringWriter();
        var exit = await ResetPasswordCommand.RunAsync(
            [.. args, $"--Queueify:DataDir={DataDir}", $"--ConnectionStrings:DefaultConnection=DataSource={Database}"], output, error);
        return (exit, output.ToString(), error.ToString());
    }

    private static Task<HttpResponseMessage> ResetAsync(WebApplicationFactory<Program> server, string link, string email, string password) =>
        PostFormAsync(Client(server), link, "reset-password",
            ("Input.Code", ""), ("Input.Email", email), ("Input.Password", password), ("Input.ConfirmPassword", password));

    private async Task<string> LinkAsync() => ResetLink().Match((await RunAsync(ResetPasswordCommand.Name, Email)).Output).Value;

    private static async Task<string> TextOf(HttpResponseMessage response) => WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Ct));

    /// <summary>The program as an administrator starts it, in its own process.</summary>
    private async Task<(int Exit, string Output, string Error)> ProgramAsync(params string[] args)
    {
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = AppContext.BaseDirectory,
        };
        string[] all = [Path.Combine(AppContext.BaseDirectory, "Queueify.Web.dll"), .. args,
            $"--Queueify:DataDir={DataDir}", $"--ConnectionStrings:DefaultConnection=DataSource={Database}", "--urls=http://127.0.0.1:0"];
        foreach (var arg in all) start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(Ct);
        var error = process.StandardError.ReadToEndAsync(Ct);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        limit.CancelAfter(TimeSpan.FromMinutes(1));
        try { await process.WaitForExitAsync(limit.Token); }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail("The program did not exit: it started a server.");
        }
        return (process.ExitCode, await output, await error);
    }

    private static async Task<T> WithUsersAsync<T>(WebApplicationFactory<Program> server, Func<UserManager<ApplicationUser>, ApplicationUser, Task<T>> work)
    {
        using var scope = server.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        return await work(users, (await users.FindByEmailAsync(Email))!);
    }

    [Fact]
    public async Task The_printed_link_lets_the_owner_choose_a_new_password_while_the_server_runs()
    {
        using var server = Server();
        await OwnerAsync(server);

        var (exit, output, _) = await RunAsync(ResetPasswordCommand.Name, Email);
        Assert.Equal(0, exit);
        var link = ResetLink().Match(output).Value;
        Assert.NotEmpty(link);

        var reset = await PostFormAsync(Client(server), link, "reset-password",
            ("Input.Code", ""), ("Input.Email", Email), ("Input.Password", NewPassword), ("Input.ConfirmPassword", NewPassword));
        Assert.Equal(HttpStatusCode.Redirect, reset.StatusCode);
        Assert.Contains("ResetPasswordConfirmation", reset.Headers.Location!.ToString());
        Assert.True(await SignsInAsync(server, Email, NewPassword));
        Assert.False(await SignsInAsync(server, Email, OldPassword));
    }

    [Fact]
    public async Task The_link_works_only_once()
    {
        using var server = Server();
        await OwnerAsync(server);
        var link = await LinkAsync();
        Assert.Equal(HttpStatusCode.Redirect, (await ResetAsync(server, link, Email, NewPassword)).StatusCode);

        var again = await ResetAsync(server, link, Email, "An0ther-passw0rd!");

        Assert.Contains(Loc.English["web.acct.reset.invalid"], await TextOf(again));
        Assert.True(await SignsInAsync(server, Email, NewPassword));
    }

    [Theory]
    [InlineData(Email)]
    [InlineData("nobody@example.com")]
    public async Task A_link_that_does_not_fit_says_the_same_whether_or_not_the_account_exists(string email)
    {
        using var server = Server();
        await OwnerAsync(server);

        var response = await ResetAsync(server, "/Account/ResetPassword?code=YWJj", email, NewPassword);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(Loc.English["web.acct.reset.invalid"], await TextOf(response));
    }

    [Fact]
    public async Task The_program_itself_runs_the_command_and_exits_without_starting_a_server()
    {
        using var server = Server();
        await OwnerAsync(server);

        var (exit, output, error) = await ProgramAsync(ResetPasswordCommand.Name, Email);

        Assert.True(exit == 0, error);
        Assert.NotEmpty(ResetLink().Match(output).Value);
        Assert.Contains(DataDir, output);
        Assert.DoesNotContain("Now listening", output);
    }

    [Fact]
    public async Task A_mistyped_command_does_not_start_a_second_server()
    {
        var (exit, _, error) = await ProgramAsync("reset-pasword", Email);

        Assert.Equal(2, exit);
        Assert.Contains("reset-pasword", error);
        Assert.False(Directory.Exists(_root));
    }

    [Fact]
    public async Task Unreadable_data_is_reported_in_words()
    {
        Directory.CreateDirectory(Path.Combine(DataDir, "keys"));
        File.WriteAllText(Database, "this is not a database");

        var (exit, output, error) = await RunAsync(ResetPasswordCommand.Name, Email);

        Assert.Equal(1, exit);
        Assert.Empty(output);
        Assert.Contains(DataDir, error);
        Assert.DoesNotContain("   at ", error);
    }

    [Fact]
    public async Task A_locked_account_is_unlocked()
    {
        using var server = Server();
        await OwnerAsync(server);
        for (var i = 0; i < 6; i++) await SignsInAsync(server, Email, "Wrong-pass1!");
        Assert.False(await SignsInAsync(server, Email, OldPassword));

        await RunAsync(ResetPasswordCommand.Name, Email);

        Assert.True(await SignsInAsync(server, Email, OldPassword));
    }

    [Fact]
    public async Task Two_factor_stays_on_and_the_command_says_so()
    {
        using var server = Server();
        await OwnerAsync(server);
        await WithUsersAsync(server, (users, user) => users.SetTwoFactorEnabledAsync(user, true));

        var (exit, output, _) = await RunAsync(ResetPasswordCommand.Name, Email);

        Assert.Equal(0, exit);
        Assert.Contains(Loc.English["cli.reset.two_factor"], output);
        Assert.True(await WithUsersAsync(server, (users, user) => users.GetTwoFactorEnabledAsync(user)));
    }

    [Fact]
    public async Task An_unknown_address_fails_and_creates_no_account()
    {
        using var server = Server();
        await OwnerAsync(server);

        var (exit, output, error) = await RunAsync(ResetPasswordCommand.Name, "nobody@example.com");

        Assert.NotEqual(0, exit);
        Assert.Empty(output);
        Assert.Contains("nobody@example.com", error);
        using var scope = server.Services.CreateScope();
        Assert.Single(scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().Users.ToList());
    }

    [Fact]
    public async Task A_missing_address_fails_with_the_usage()
    {
        var (exit, _, error) = await RunAsync(ResetPasswordCommand.Name);

        Assert.NotEqual(0, exit);
        Assert.Contains("reset-password <email>", error);
    }

    [Fact]
    public async Task A_wrong_data_folder_fails_and_creates_nothing()
    {
        var (exit, _, error) = await RunAsync(ResetPasswordCommand.Name, Email);

        Assert.NotEqual(0, exit);
        Assert.Contains(DataDir, error);
        Assert.Contains("Batea__DataDir", error);
        Assert.False(Directory.Exists(_root));
    }

    [Fact]
    public async Task The_command_reads_the_new_setting_name_too()
    {
        var error = new StringWriter();

        // No data there: the folder it looked in is named, which shows where the setting came from.
        var exit = await ResetPasswordCommand.RunAsync([ResetPasswordCommand.Name, Email, $"--Batea:DataDir={DataDir}"], new StringWriter(), error);

        Assert.NotEqual(0, exit);
        Assert.Contains(DataDir, error.ToString());
    }

    [Fact]
    public async Task A_damaged_link_is_called_invalid_instead_of_failing()
    {
        using var server = Server();

        var response = await Client(server).GetAsync("/Account/ResetPassword?code=a", Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("InvalidPasswordReset", response.Headers.Location!.ToString());
    }

    [Theory]
    [InlineData("es")]
    [InlineData("en")]
    public async Task The_login_page_says_who_can_reset_a_password(string language)
    {
        using var server = Server();
        var client = Client(server);
        client.DefaultRequestHeaders.Add("Cookie", $"qlang={language}");

        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/Account/Login", Ct));

        var texts = language == "es" ? Loc.Spanish : Loc.English;
        Assert.Contains(texts["web.auth.forgot.how"], html);
        Assert.Contains("\"https://github.com/PAumedes/Batea/blob/main/docs/HOSTING.md#forgotten-password\"", html);
    }

    [Theory]
    [InlineData("/Account/ForgotPassword")]
    [InlineData("/Account/ResendEmailConfirmation")]
    [InlineData("/Account/RegisterConfirmation?email=owner@example.com")]
    public async Task No_page_promises_an_email(string path)
    {
        using var server = Server();

        Assert.Equal(HttpStatusCode.NotFound, (await Client(server).GetAsync(path, Ct)).StatusCode);
    }

    [Fact]
    public async Task The_address_changes_with_the_current_password()
    {
        using var server = Server();
        var client = await OwnerAsync(server);

        var response = await PostFormAsync(client, "/Account/Manage/Email", "change-email",
            ("Input.NewEmail", "new@example.com"), ("Input.Password", OldPassword));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.True(await SignsInAsync(server, "new@example.com", OldPassword));
        Assert.False(await SignsInAsync(server, Email, OldPassword));
    }

    [Fact]
    public async Task Changing_the_address_ends_everything_else_made_for_the_account()
    {
        // Cookies are checked on every request here, instead of every half hour.
        using var server = Server().WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.Zero)));
        var client = await OwnerAsync(server);
        var elsewhere = Client(server);
        await PostFormAsync(elsewhere, "/Account/Login", "login", ("Input.Email", Email), ("Input.Password", OldPassword));
        var link = await LinkAsync();
        string token;
        using (var scope = server.Services.CreateScope())
        {
            var user = await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByEmailAsync(Email);
            token = (await scope.ServiceProvider.GetRequiredService<PersonalAccessTokens>().CreateAsync(user!.Id, "test PC", Ct)).Token;
        }
        async Task<HttpStatusCode> SyncAsync() => (await Client(server).SendAsync(SyncFactory.Post(token, "{\"albums\":[]}"), Ct)).StatusCode;
        Assert.Equal(HttpStatusCode.OK, await SyncAsync());

        var change = await PostFormAsync(client, "/Account/Manage/Email", "change-email",
            ("Input.NewEmail", "new@example.com"), ("Input.Password", OldPassword));
        Assert.Equal(HttpStatusCode.Redirect, change.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, await SyncAsync());
        Assert.Contains(Loc.English["web.acct.reset.invalid"], await TextOf(await ResetAsync(server, link, "new@example.com", NewPassword)));
        Assert.Equal(HttpStatusCode.Redirect, (await elsewhere.GetAsync("/Account/Manage/Email", Ct)).StatusCode);
        var here = await client.GetAsync("/Account/Manage/Email", Ct);
        Assert.Equal(HttpStatusCode.OK, here.StatusCode);
        Assert.Contains("value=\"new@example.com\"", await TextOf(here));
    }

    [Fact]
    public async Task An_address_another_account_has_is_refused()
    {
        using var server = Server();
        var client = await OwnerAsync(server);
        using (var scope = server.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True((await users.CreateAsync(new ApplicationUser { UserName = "friend@example.com", Email = "friend@example.com" }, OldPassword)).Succeeded);
        }

        var response = await PostFormAsync(client, "/Account/Manage/Email", "change-email",
            ("Input.NewEmail", "friend@example.com"), ("Input.Password", OldPassword));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(await SignsInAsync(server, Email, OldPassword));
    }

    [Fact]
    public async Task The_address_stays_without_the_current_password()
    {
        using var server = Server();
        var client = await OwnerAsync(server);

        var response = await PostFormAsync(client, "/Account/Manage/Email", "change-email",
            ("Input.NewEmail", "new@example.com"), ("Input.Password", "Wrong-pass1!"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(await SignsInAsync(server, "new@example.com", OldPassword));
        Assert.True(await SignsInAsync(server, Email, OldPassword));
    }
}
