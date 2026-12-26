using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Queueify.Services;
using Queueify.Web.Components;
using Queueify.Web.Components.Account;
using Queueify.Web.Ocr;
using Queueify.Web.Services;
using Queueify.Web.Sync;

// An administrator command, run beside a working server: it must not listen, migrate or create anything.
if (args is [ResetPasswordCommand.Name, ..]) return await ResetPasswordCommand.RunAsync(args, Console.Out, Console.Error);
// Any other bare word is a mistyped command, not a wish for a second server. Settings come as --Key=value or Key=value.
if (args is [var word, ..] && word is not ['-' or '/', ..] && !word.Contains('='))
{
    Console.Error.WriteLine(Loc.F("cli.unknown", word, ResetPasswordCommand.Name));
    return 2;
}

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<IdentityRedirectManager>();
builder.Services.AddScoped<AuthenticationStateProvider, IdentityRevalidatingAuthenticationStateProvider>();

builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = IdentityConstants.ApplicationScheme;
        options.DefaultSignInScheme = IdentityConstants.ExternalScheme;
    })
    .AddIdentityCookies();

var connectionString = QueueifyStorageExtensions.AccountConnectionString(builder.Configuration, builder.Environment);
builder.Services.AddQueueifyAccounts(connectionString);
if (builder.Environment.IsDevelopment()) builder.Services.AddDatabaseDeveloperPageExceptionFilter();

builder.AddQueueifyUi();
builder.Services.AddQueueifyOcr(builder.Configuration, builder.Environment);
builder.Services.AddQueueifyData();
builder.Services.AddQueueifySync();

var app = builder.Build();
app.UseQueueifySecureScheme();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAntiforgery();
app.MapQueueifyUi();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

// Add additional endpoints required by the Identity /Account Razor components.
app.MapAdditionalIdentityEndpoints();

app.MapQueueifyPhoto();
app.MapQueueifyData();
app.MapQueueifySync();

app.MapGet("/healthz", () => Results.Ok("ok")).AllowAnonymous();

app.Run();
return 0;
public partial class Program;
