using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using BicycleRacing.Database;
using BicycleRacing.Database.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BicycleRacing.Tests;

public partial class EnterAccountTests
{
    private const string SettingsUrl = "/Identity/Account/Manage";

    [Fact]
    public async Task ProfileAndBothEditorsHaveTheirOwnFormsAndNavigation()
    {
        using var app = new AccountApplication();
        using var client = await SignedInSettingsClientAsync(app);
        var response = await client.GetAsync(SettingsUrl);
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        foreach (var section in new[] { "display-name", "bio", "profile-picture", "banner-image", "profile", "email", "security", "personal-data" })
        {
            Assert.Contains($"id=\"{section}\"", html);
            Assert.Matches($"href=\"/Identity/Account/Manage(?:/Index)?#{section}\"", html);
        }
        Assert.Contains("name=\"Profile.Username\"", html);
        Assert.Contains("name=\"Customization.DisplayName\"", html);
        Assert.Contains("/js/account-forms.js", html);
        Assert.Contains("/js/account-settings.js", html);
        Assert.Contains("/js/account-workspace.js", html);
        Assert.Contains("data-account-panel=\"customization\"", html);
        Assert.Contains("data-account-panel=\"options\"", html);
        Assert.Contains("data-account-panel=\"overview\"", html);
        Assert.Contains("enctype=\"multipart/form-data\"", html);
        Assert.Contains("View profile", html);
        Assert.DoesNotContain("account-choices", html);
        Assert.Matches(@"/css/account-settings(?:\.[a-z0-9]+)?\.css", html);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        Assert.Contains("aria-label=\"Open account menu\"", html);
        Assert.Contains("data-account-handle>@Rider_123</span>", html);
        foreach (var tab in new[] { "overview", "customization", "options" })
            Assert.Matches($"href=\"/Identity/Account/Manage(?:/Index)?#{tab}\"", html);
        Assert.Single(Regex.Matches(html, "<span>Logout</span>"));
        Assert.DoesNotContain("data-account-greeting", html);
    }

    [Fact]
    public async Task CustomizationAndProfileSaveIndependentlyAndProfileRefreshesSession()
    {
        using var app = new AccountApplication();
        using var client = await SignedInSettingsClientAsync(app);
        Assert.Equal(HttpStatusCode.OK, (await SubmitSettingsAsync(client, "Customization", new()
        {
            ["Customization.DisplayName"] = "Fast Rider #42!",
            ["Profile.Username"] = "MustNotChange",
            ["Profile.PhoneNumber"] = "+359000000000"
        })).StatusCode);
        using (var beforeProfileScope = app.Services.CreateScope())
        {
            var beforeProfile = await beforeProfileScope.ServiceProvider.GetRequiredService<UserManager<User>>()
                .FindByEmailAsync("rider@example.com");
            Assert.Equal("Rider_123", beforeProfile!.UserName);
            Assert.Null(beforeProfile.PhoneNumber);
            Assert.Equal("Fast Rider #42!", beforeProfile.DisplayName);
        }
        var response = await SubmitSettingsAsync(client, "Profile", new()
        {
            ["Profile.Username"] = "New_Handle",
            ["Customization.DisplayName"] = "Must not overwrite customization",
            ["Profile.PhoneNumber"] = "+359888123456",
            ["Id"] = "another-user"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("New_Handle", body.GetProperty("username").GetString());
        using var scope = app.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var user = await users.FindByEmailAsync("rider@example.com");
        Assert.Equal("New_Handle", user!.UserName);
        Assert.Equal("NEW_HANDLE", user.NormalizedUserName);
        Assert.Equal("Fast Rider #42!", user.DisplayName);
        Assert.Equal("+359888123456", user.PhoneNumber);
        Assert.Contains("data-account-handle>@New_Handle</span>", await client.GetStringAsync(SettingsUrl));

        using var anotherClient = app.CreateAccountClient();
        Assert.Equal(HttpStatusCode.Redirect, (await SubmitAsync(anotherClient, LoginFields())).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anotherClient.GetAsync(SettingsUrl)).StatusCode);
    }

    [Theory]
    [InlineData("Profile.Username", "RIDER_123", true)]
    [InlineData("Profile.Username", "Other_Rider", false)]
    [InlineData("Profile.Username", "invalid-handle", false)]
    [InlineData("Profile.Username", "кирилица", false)]
    [InlineData("Customization.DisplayName", "Other Rider! #42", true)]
    [InlineData("Customization.DisplayName", "", true)]
    [InlineData("Customization.DisplayName", "José", false)]
    [InlineData("Customization.DisplayName", "line\nbreak", false)]
    [InlineData("Customization.DisplayName", "line\tbreak", false)]
    [InlineData("Customization.DisplayName", "DEL\u007f", false)]
    [InlineData("Customization.DisplayName", "abcdefghijklmnopqrstuvwxyzabcdefghijklmnopqrstuvwxyzabcdefghijklmnopqrstuvwxyzabc", false)]
    [InlineData("Customization.Bio", "Racing bikes. Riding hills. 🚲", true)]
    [InlineData("Customization.Bio", "", true)]
    [InlineData("Email.NewEmail", "other@example.com", false)]
    [InlineData("Email.NewEmail", "RIDER@example.com", true)]
    [InlineData("Password.CurrentPassword", "wrong", false)]
    [InlineData("Password.CurrentPassword", "Ride123!", true)]
    [InlineData("Password.NewPassword", "abcdef", false)]
    [InlineData("Password.NewPassword", "NewRide123!", true)]
    public async Task SettingsBlurValidationUsesCurrentAccountAndSharedRules(string field, string value, bool valid)
    {
        using var app = new AccountApplication();
        using var client = await SignedInSettingsClientAsync(app);
        await CreateOtherSettingsUserAsync(app);
        var response = await SubmitSettingsAsync(client, "Validate", new() { ["field"] = field, [field] = value });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        if (valid) Assert.Equal(JsonValueKind.True, body.ValueKind);
        else
        {
            Assert.Equal(JsonValueKind.String, body.ValueKind);
            Assert.False(string.IsNullOrEmpty(body.GetString()));
        }
    }

    [Theory]
    [InlineData("Profile.Username", "other_rider")]
    [InlineData("Profile.Username", "rider.name")]
    [InlineData("Profile.Username", "")]
    [InlineData("Customization.DisplayName", "кирилица")]
    [InlineData("Customization.DisplayName", "control\u0001")]
    public async Task InvalidSettingsSaveReturnsFieldErrorsAndDoesNotPersistPartialChanges(string field, string value)
    {
        using var app = new AccountApplication();
        using var client = await SignedInSettingsClientAsync(app);
        await CreateOtherSettingsUserAsync(app);
        var fields = new Dictionary<string, string>
        {
            ["Profile.Username"] = "New_Handle", ["Customization.DisplayName"] = "Should not persist"
        };
        fields[field] = value;
        var handler = field.StartsWith("Customization.", StringComparison.Ordinal) ? "Customization" : "Profile";
        var response = await SubmitSettingsAsync(client, handler, fields);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.NotEmpty(body.GetProperty("errors").GetProperty(field).EnumerateArray());
        using var scope = app.Services.CreateScope();
        var user = await scope.ServiceProvider.GetRequiredService<UserManager<User>>().FindByEmailAsync("rider@example.com");
        Assert.Equal("Rider_123", user!.UserName);
        Assert.Null(user.DisplayName);
    }

    [Fact]
    public async Task DisplayNamesCanBeDuplicatedClearedAndIncludedInPersonalData()
    {
        using var app = new AccountApplication();
        using var client = await SignedInSettingsClientAsync(app);
        await CreateOtherSettingsUserAsync(app);
        var fields = new Dictionary<string, string>
        {
            ["Customization.DisplayName"] = "Other Rider! #42"
        };
        Assert.Equal(HttpStatusCode.OK, (await SubmitSettingsAsync(client, "Customization", fields)).StatusCode);
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(2, await db.Users.CountAsync(user => user.DisplayName == "Other Rider! #42"));
        }
        var download = await SubmitSettingsAsync(client, null, new(), path: SettingsUrl + "/DownloadPersonalData");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("Other Rider! #42", (await download.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("DisplayName").GetString());

        fields["Customization.DisplayName"] = "";
        Assert.Equal(HttpStatusCode.OK, (await SubmitSettingsAsync(client, "Customization", fields)).StatusCode);
        using var finalScope = app.Services.CreateScope();
        Assert.Null((await finalScope.ServiceProvider.GetRequiredService<UserManager<User>>().FindByEmailAsync("rider@example.com"))!.DisplayName);
    }

    [Fact]
    public async Task ChangingEmailRequiresConfirmationAndPreservesHandle()
    {
        using var app = new AccountApplication();
        using var client = await SignedInSettingsClientAsync(app);
        var response = await SubmitSettingsAsync(client, "Email", new() { ["Email.NewEmail"] = "new@example.com" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("new@example.com", app.Email.Recipient);
        using (var scope = app.Services.CreateScope())
        {
            Assert.NotNull(await scope.ServiceProvider.GetRequiredService<UserManager<User>>().FindByEmailAsync("rider@example.com"));
        }
        response = await client.GetAsync(ConfirmationUrl(app));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Your email has been changed.", await response.Content.ReadAsStringAsync());
        using var finalScope = app.Services.CreateScope();
        var users = finalScope.ServiceProvider.GetRequiredService<UserManager<User>>();
        Assert.Null(await users.FindByEmailAsync("rider@example.com"));
        var user = await users.FindByEmailAsync("new@example.com");
        Assert.Equal("Rider_123", user!.UserName);
        Assert.True(user.EmailConfirmed);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(SettingsUrl)).StatusCode);
    }

    [Fact]
    public async Task PasswordSectionChecksCurrentPasswordAndChangesOnlyPassword()
    {
        using var app = new AccountApplication();
        using var client = await SignedInSettingsClientAsync(app);
        var fields = new Dictionary<string, string>
        {
            ["Password.CurrentPassword"] = "wrong",
            ["Password.NewPassword"] = "NewRide123!",
            ["Password.ConfirmPassword"] = "NewRide123!"
        };
        var response = await SubmitSettingsAsync(client, "Password", fields);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.True((await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").TryGetProperty("Password.CurrentPassword", out _));
        fields["Password.CurrentPassword"] = "Ride123!";
        Assert.Equal(HttpStatusCode.OK, (await SubmitSettingsAsync(client, "Password", fields)).StatusCode);
        using var scope = app.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var user = await users.FindByEmailAsync("rider@example.com");
        Assert.True(await users.CheckPasswordAsync(user!, "NewRide123!"));
        Assert.False(await users.CheckPasswordAsync(user!, "Ride123!"));
        Assert.Equal("Rider_123", user!.UserName);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(SettingsUrl)).StatusCode);
    }

    [Fact]
    public async Task SettingsRequireAuthenticationAndAntiforgery()
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync(SettingsUrl)).StatusCode);
        await CreateUserAsync(app, confirmed: true);
        await SubmitAsync(client, LoginFields());
        var fields = new FormUrlEncodedContent(new Dictionary<string, string> { ["Profile.Username"] = "new_handle" });
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync(SettingsUrl + "?handler=Profile", fields)).StatusCode);
    }

    [Theory]
    [InlineData("EnableAuthenticator")]
    [InlineData("ChangePassword")]
    [InlineData("Email")]
    [InlineData("DeletePersonalData")]
    public async Task IdentityWorkflowsKeepSidebarPointingToSettingsSections(string page)
    {
        using var app = new AccountApplication();
        using var client = await SignedInSettingsClientAsync(app);
        var response = await client.GetAsync(SettingsUrl + "/" + page);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Matches("href=\"/Identity/Account/Manage(?:/Index)?#profile\"", await response.Content.ReadAsStringAsync());
    }

    private static async Task<HttpClient> SignedInSettingsClientAsync(AccountApplication app)
    {
        var client = app.CreateAccountClient();
        await CreateUserAsync(app, confirmed: true);
        Assert.Equal(HttpStatusCode.Redirect, (await SubmitAsync(client, LoginFields())).StatusCode);
        return client;
    }

    private static async Task CreateOtherSettingsUserAsync(AccountApplication app)
    {
        using var scope = app.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        Assert.True((await users.CreateAsync(new User
        {
            UserName = "Other_Rider", Email = "other@example.com", EmailConfirmed = true, DisplayName = "Other Rider! #42"
        }, "Ride123!")).Succeeded);
    }

    private static async Task<HttpResponseMessage> SubmitSettingsAsync(HttpClient client, string? handler,
        Dictionary<string, string> fields, string? path = null)
    {
        var html = await client.GetStringAsync(SettingsUrl);
        fields["__RequestVerificationToken"] = WebUtility.HtmlDecode(Regex.Match(html,
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
        using var request = new HttpRequestMessage(HttpMethod.Post, path ?? SettingsUrl + "?handler=" + handler)
        {
            Content = new FormUrlEncodedContent(fields)
        };
        request.Headers.Add("X-Requested-With", "XMLHttpRequest");
        return await client.SendAsync(request);
    }
}
