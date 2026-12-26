using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Queueify.Services;
using Queueify.Web.Data;
using Queueify.Web.Services;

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
        Assert.False(Directory.Exists(_root));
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
        Assert.Contains("docs/HOSTING.md", html);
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
