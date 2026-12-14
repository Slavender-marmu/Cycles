using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using BicycleRacing.Database;
using BicycleRacing.Database.Entities;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace BicycleRacing.Tests;

public partial class EnterAccountTests
{
    [Fact]
    public async Task PageContainsBothFormsPostingToTheCustomUrl()
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        var response = await client.GetAsync("/enter-account");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, Regex.Matches(html, "action=\"/enter-account\"").Count);
        Assert.Contains("name=\"Signup.Username\"", html);
        Assert.Contains("name=\"Signup.Email\"", html);
        Assert.Contains("name=\"Login.Email\"", html);
        Assert.Contains("__RequestVerificationToken", html);
        Assert.Contains("id=\"password-help\"", html);
        Assert.Contains("an uppercase letter, a lowercase letter, a number, a symbol", html);
        Assert.Contains("/js/account-forms.js", html);
    }

    [Fact]
    public async Task FieldValidationRequiresAntiforgeryAndDoesNotAcceptUnknownFields()
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        var response = await client.PostAsync("/enter-account/validate-signup-field",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["field"] = "Signup.Username" }));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        response = await SubmitAsync(client, new() { ["field"] = "Login.Email" },
            path: "/enter-account/validate-signup-field");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("Signup.Username", "rider_123", "already taken")]
    [InlineData("Signup.Email", "RIDER@example.com", "already taken")]
    [InlineData("Signup.Username", "invalid-handle", "Latin letters")]
    [InlineData("Signup.Email", "not-an-email", "not a valid e-mail address")]
    [InlineData("Signup.Password", "abcdef", "Passwords must have")]
    [InlineData("Signup.ConfirmPassword", "different", "do not match")]
    [InlineData("Signup.Username", "", "required")]
    public async Task FieldValidationChecksAvailabilityAndIdentityRulesWithoutCreatingAccounts(
        string field, string value, string expectedError)
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        await CreateUserAsync(app, confirmed: true);
        var fields = new Dictionary<string, string> { ["field"] = field, [field] = value };
        if (field == "Signup.ConfirmPassword") fields["Signup.Password"] = "Ride123!";
        var response = await SubmitAsync(client, fields, path: "/enter-account/validate-signup-field");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(expectedError, await response.Content.ReadFromJsonAsync<string>());
        using var scope = app.Services.CreateScope();
        Assert.Single(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.ToListAsync());
        Assert.Empty(app.Email.Body);
    }

    [Theory]
    [InlineData("Signup.Username", "new_handle")]
    [InlineData("Signup.Email", "new@example.com")]
    [InlineData("Signup.Password", "Ride123!")]
    [InlineData("Signup.ConfirmPassword", "Ride123!")]
    public async Task FieldValidationIgnoresUnrelatedEmptyFields(string field, string value)
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        var fields = new Dictionary<string, string> { ["field"] = field, [field] = value };
        if (field == "Signup.ConfirmPassword") fields["Signup.Password"] = "Ride123!";
        var response = await SubmitAsync(client, fields, path: "/enter-account/validate-signup-field");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(await response.Content.ReadFromJsonAsync<bool>());
    }

    [Theory]
    [InlineData("Signup.Username", "", false)]
    [InlineData("Signup.ConfirmPassword", "different", false)]
    [InlineData("Signup.Username", "rider_123", true)]
    [InlineData("Signup.Email", "RIDER@example.com", true)]
    [InlineData("Signup.Password", "abcdef", false)]
    public async Task AjaxSignupReturnsFieldErrorsWithoutRedirectOrCreatingAccount(string field, string value, bool existingUser)
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        if (existingUser) await CreateUserAsync(app, confirmed: true);
        var fields = SignupFields();
        fields[field] = value;
        if (field == "Signup.Password") fields["Signup.ConfirmPassword"] = value;
        var response = await SubmitAsync(client, fields, ajax: true);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Null(response.Headers.Location);
        var body = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        Assert.NotEmpty(body.GetProperty("errors").GetProperty(field).EnumerateArray());
        Assert.DoesNotContain("Set-Cookie", response.Headers.Select(header => header.Key));
        using var scope = app.Services.CreateScope();
        Assert.Equal(existingUser ? 1 : 0, await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.CountAsync());
        Assert.Empty(app.Email.Body);
    }

    [Fact]
    public async Task AjaxSignupNavigatesToVerificationAndConfirmationAutomaticallySignsIn()
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        var response = await SubmitAsync(client, SignupFields(), ajax: true);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(response.Headers.Location);
        Assert.DoesNotContain("Set-Cookie", response.Headers.Select(header => header.Key));
        var body = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        var redirectUrl = body.GetProperty("redirectUrl").GetString();
        Assert.StartsWith("/Identity/Account/RegisterConfirmation", redirectUrl);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(redirectUrl)).StatusCode);
        response = await client.GetAsync(ConfirmationUrl(app));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Identity/Account/Manage")).StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SignupSignsInImmediatelyWhenConfirmationIsDisabled(bool ajax)
    {
        using var app = new AccountApplication(requireConfirmedAccount: false);
        using var client = app.CreateAccountClient();
        var fields = SignupFields();
        fields["returnUrl"] = "/Home/Privacy";
        var response = await SubmitAsync(client, fields, ajax: ajax);

        if (ajax)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
            Assert.Equal("/Home/Privacy", body.GetProperty("redirectUrl").GetString());
        }
        else
        {
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Equal("/Home/Privacy", response.Headers.Location?.OriginalString);
        }

        Assert.Contains("Set-Cookie", response.Headers.Select(header => header.Key));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Identity/Account/Manage")).StatusCode);
        Assert.Equal("rider@example.com", app.Email.Recipient);
        Assert.Contains("/Identity/Account/ConfirmEmail", app.Email.Body);
    }

    [Theory]
    [InlineData("Login")]
    [InlineData("Register")]
    public async Task LegacyPagesRedirectToEnterAccountAndPreserveReturnUrl(string page)
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        var response = await client.GetAsync($"/Identity/Account/{page}?returnUrl=%2FHome%2FPrivacy");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/enter-account?returnUrl=%2FHome%2FPrivacy", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task ProtectedIdentityPageChallengesAtCustomUrl()
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        var response = await client.GetAsync("/Identity/Account/Manage");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/enter-account", response.Headers.Location?.AbsolutePath);
    }

    [Fact]
    public async Task PostRequiresAntiforgeryToken()
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        var response = await client.PostAsync("/enter-account", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["form"] = "login" }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task SignupCreatesHashedAccountAndSendsConfirmationWithoutValidatingLoginForm()
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        var response = await SubmitAsync(client, SignupFields());

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/Identity/Account/RegisterConfirmation", response.Headers.Location?.OriginalString);
        using var scope = app.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var user = await users.FindByEmailAsync("rider@example.com");
        Assert.NotNull(user);
        Assert.Equal("Rider_123", user.UserName);
        Assert.False(user.EmailConfirmed);
        Assert.NotEqual("Ride123!", user.PasswordHash);
        Assert.True(await users.CheckPasswordAsync(user, "Ride123!"));
        Assert.Equal("rider@example.com", app.Email.Recipient);
        Assert.Contains("/Identity/Account/ConfirmEmail", app.Email.Body);
        Assert.DoesNotContain("Set-Cookie", response.Headers.Select(header => header.Key));
    }

    [Fact]
    public async Task InvalidSignupOnlyShowsSignupErrorsAndDoesNotCreateUser()
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        var fields = SignupFields();
        fields["Signup.ConfirmPassword"] = "different";
        var response = await SubmitAsync(client, fields);
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("&#x27;Confirm password&#x27; and &#x27;Password&#x27; do not match.", html);
        Assert.DoesNotMatch("<span[^>]*field-validation-error[^>]*data-valmsg-for=\"Login\\.", html);
        using var scope = app.Services.CreateScope();
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.ToListAsync());
    }

    [Fact]
    public async Task DuplicateSignupAndIdentityPasswordRulesAreDisplayed()
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        await CreateUserAsync(app, confirmed: true);
        var duplicate = await SubmitAsync(client, SignupFields());
        Assert.Contains("is already taken", await duplicate.Content.ReadAsStringAsync());

        var fields = SignupFields();
        fields["Signup.Email"] = "another@example.com";
        fields["Signup.Password"] = fields["Signup.ConfirmPassword"] = "abcdef";
        var weakPassword = await SubmitAsync(client, fields);
        Assert.Contains("Passwords must have", await weakPassword.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("")]
    [InlineData("rider.name")]
    [InlineData("rider-name")]
    [InlineData("rider name")]
    [InlineData("rider@example.com")]
    [InlineData("колоездач")]
    [InlineData("ridér")]
    [InlineData("rider\n")]
    [InlineData("abcdefghijklmnopqrstuvwxyz1234567")]
    public async Task SignupRejectsMissingOrInvalidHandles(string username)
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        var fields = SignupFields();
        fields["Signup.Username"] = username;
        var response = await SubmitAsync(client, fields);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Matches("<span[^>]*field-validation-error[^>]*data-valmsg-for=\"Signup\\.Username\"",
            await response.Content.ReadAsStringAsync());
        using var scope = app.Services.CreateScope();
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.ToListAsync());
        Assert.Empty(app.Email.Body);
    }

    [Theory]
    [InlineData("rider_123", "another@example.com")]
    [InlineData("another_rider", "RIDER@example.com")]
    public async Task SignupRequiresUniqueHandleAndEmailIgnoringCase(string username, string email)
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        await CreateUserAsync(app, confirmed: true);
        var fields = SignupFields();
        fields["Signup.Username"] = username;
        fields["Signup.Email"] = email;
        var response = await SubmitAsync(client, fields);

        Assert.Contains("is already taken", await response.Content.ReadAsStringAsync());
        using var scope = app.Services.CreateScope();
        Assert.Single(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.ToListAsync());
    }

    [Theory]
    [InlineData("/Home/Privacy", "/Home/Privacy")]
    [InlineData(null, "/")]
    [InlineData("https://example.com/elsewhere", null)]
    [InlineData("//example.com/elsewhere", null)]
    public async Task EmailConfirmationSignsInAndRejectsExternalRedirects(string? returnUrl, string? expectedLocation)
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        await SubmitAsync(client, SignupFields());
        var confirmationUrl = Regex.Replace(ConfirmationUrl(app), @"&returnUrl=[^&]*", "");
        if (returnUrl is not null)
        {
            confirmationUrl += "&returnUrl=" + Uri.EscapeDataString(returnUrl);
        }
        var response = await client.GetAsync(confirmationUrl);

        Assert.Equal(expectedLocation is null ? HttpStatusCode.InternalServerError : HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(expectedLocation, response.Headers.Location?.OriginalString);
        if (expectedLocation is null)
        {
            return;
        }
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), cookie =>
            cookie.StartsWith(".AspNetCore.Identity.Application=") && !cookie.Contains("expires="));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Identity/Account/Manage")).StatusCode);
        using var scope = app.Services.CreateScope();
        Assert.True((await scope.ServiceProvider.GetRequiredService<UserManager<User>>()
            .FindByEmailAsync("rider@example.com"))!.EmailConfirmed);
    }

    [Fact]
    public async Task UsedConfirmationLinkCannotSignInAgain()
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        await SubmitAsync(client, SignupFields());
        var url = ConfirmationUrl(app);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync(url)).StatusCode);

        using var anotherClient = app.CreateAccountClient();
        var response = await anotherClient.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("already confirmed", await response.Content.ReadAsStringAsync());
        Assert.DoesNotContain("Set-Cookie", response.Headers.Select(header => header.Key));
        Assert.Equal(HttpStatusCode.Redirect, (await anotherClient.GetAsync("/Identity/Account/Manage")).StatusCode);
    }

    [Theory]
    [InlineData("invalid-token")]
    [InlineData("!!!")]
    [InlineData("")]
    public async Task InvalidConfirmationDoesNotConfirmOrSignIn(string code)
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        var user = await CreateUserAsync(app, confirmed: false);
        var response = await client.GetAsync($"/Identity/Account/ConfirmEmail?userId={user.Id}&code={code}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Unable to confirm", await response.Content.ReadAsStringAsync());
        Assert.DoesNotContain("Set-Cookie", response.Headers.Select(header => header.Key));
        using var scope = app.Services.CreateScope();
        Assert.False((await scope.ServiceProvider.GetRequiredService<UserManager<User>>().FindByIdAsync(user.Id))!.EmailConfirmed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConfirmationDoesNotBypassLockoutOrTwoFactor(bool lockedOut)
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        await SubmitAsync(client, SignupFields());
        string url;
        using (var scope = app.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
            var user = await users.FindByEmailAsync("rider@example.com");
            var result = lockedOut
                ? await users.SetLockoutEndDateAsync(user!, DateTimeOffset.UtcNow.AddMinutes(5))
                : await users.SetTwoFactorEnabledAsync(user!, true);
            Assert.True(result.Succeeded);
            url = await GenerateConfirmationUrlAsync(users, user!);
        }

        var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Your email is confirmed. Please log in", await response.Content.ReadAsStringAsync());
        Assert.DoesNotContain("Set-Cookie", response.Headers.Select(header => header.Key));
    }

    [Fact]
    public async Task LegacyEmailUsernameCanStillConfirmAndLogIn()
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        string url;
        using (var scope = app.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
            var user = new User { UserName = "rider@example.com", Email = "rider@example.com" };
            Assert.True((await users.CreateAsync(user, "Ride123!")).Succeeded);
            url = await GenerateConfirmationUrlAsync(users, user);
        }

        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync(url)).StatusCode);
        using var anotherClient = app.CreateAccountClient();
        Assert.Equal(HttpStatusCode.Redirect, (await SubmitAsync(anotherClient, LoginFields())).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anotherClient.GetAsync("/Identity/Account/Manage")).StatusCode);
    }

    [Theory]
    [InlineData("/Home/Privacy", "/Home/Privacy")]
    [InlineData(null, "/")]
    [InlineData("https://example.com/elsewhere", null)]
    [InlineData("//example.com/elsewhere", null)]
    public async Task LoginSetsPersistentCookieAndRejectsExternalRedirects(string? returnUrl, string? expectedLocation)
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        await CreateUserAsync(app, confirmed: true);
        var fields = LoginFields();
        if (returnUrl is not null)
        {
            fields["ReturnUrl"] = returnUrl;
        }
        fields["Login.RememberMe"] = "true";
        var response = await SubmitAsync(client, fields);

        Assert.Equal(expectedLocation is null ? HttpStatusCode.InternalServerError : HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(expectedLocation, response.Headers.Location?.OriginalString);
        if (expectedLocation is null)
        {
            return;
        }
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), cookie =>
            cookie.StartsWith(".AspNetCore.Identity.Application=") && cookie.Contains("expires="));
        var manage = await client.GetAsync("/Identity/Account/Manage");
        Assert.Equal(HttpStatusCode.OK, manage.StatusCode);
    }

    [Fact]
    public async Task UnconfirmedAccountCannotLogIn()
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        await CreateUserAsync(app, confirmed: false);
        var response = await SubmitAsync(client, LoginFields());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Unable to log in.", await response.Content.ReadAsStringAsync());
        Assert.DoesNotContain("Set-Cookie", response.Headers.Select(header => header.Key));
    }

    [Fact]
    public async Task FailedPasswordsLockOutAccountAndDoNotValidateSignupForm()
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        await CreateUserAsync(app, confirmed: true);
        var fields = LoginFields();
        fields["Login.Password"] = "wrong-password";
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var response = await SubmitAsync(client, fields);
            var html = await response.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.DoesNotMatch("<span[^>]*field-validation-error[^>]*data-valmsg-for=\"Signup\\.", html);
            if (attempt == 4)
            {
                Assert.Contains("This account is temporarily locked.", html);
            }
        }
    }

    [Fact]
    public async Task TwoFactorLoginContinuesThroughIdentity()
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        await CreateUserAsync(app, confirmed: true);
        using (var scope = app.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
            var user = await users.FindByEmailAsync("rider@example.com");
            Assert.True((await users.SetTwoFactorEnabledAsync(user!, true)).Succeeded);
        }

        var response = await SubmitAsync(client, LoginFields());
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/Identity/Account/LoginWith2fa", response.Headers.Location?.OriginalString);
    }

    private static Dictionary<string, string> SignupFields() => new()
    {
        ["form"] = "signup",
        ["Signup.Username"] = "Rider_123",
        ["Signup.Email"] = "rider@example.com",
        ["Signup.Password"] = "Ride123!",
        ["Signup.ConfirmPassword"] = "Ride123!"
    };

    private static Dictionary<string, string> LoginFields() => new()
    {
        ["form"] = "login",
        ["Login.Email"] = "rider@example.com",
        ["Login.Password"] = "Ride123!"
    };

    private static async Task<HttpResponseMessage> SubmitAsync(HttpClient client, Dictionary<string, string> fields,
        bool ajax = false, string path = "/enter-account")
    {
        var html = await client.GetStringAsync("/enter-account");
        fields["__RequestVerificationToken"] = WebUtility.HtmlDecode(Regex.Match(html,
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new FormUrlEncodedContent(fields)
        };
        if (ajax) request.Headers.Add("X-Requested-With", "XMLHttpRequest");
        return await client.SendAsync(request);
    }

    private static async Task<User> CreateUserAsync(AccountApplication app, bool confirmed)
    {
        using var scope = app.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var user = new User { UserName = "Rider_123", Email = "rider@example.com", EmailConfirmed = confirmed };
        var result = await users.CreateAsync(user, "Ride123!");
        Assert.True(result.Succeeded);
        return user;
    }

    private static string ConfirmationUrl(AccountApplication app) =>
        WebUtility.HtmlDecode(Regex.Match(app.Email.Body, "href='([^']+)'").Groups[1].Value);

    private static async Task<string> GenerateConfirmationUrlAsync(UserManager<User> users, User user)
    {
        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        var code = Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(System.Text.Encoding.UTF8.GetBytes(token));
        return $"/Identity/Account/ConfirmEmail?userId={user.Id}&code={code}";
    }

    private sealed class AccountApplication(bool requireConfirmedAccount = true) : WebApplicationFactory<Program>
    {
        private readonly SqliteConnection connection = new("Data Source=:memory:");
        public CapturingEmailSender Email { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            connection.Open();
            builder.UseEnvironment("Testing");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<ApplicationDbContext>>();
                services.AddDbContext<ApplicationDbContext>(options => options.UseSqlite(connection));
                services.RemoveAll<IEmailSender>();
                services.AddSingleton<IEmailSender>(Email);
                services.Configure<IdentityOptions>(options =>
                    options.SignIn.RequireConfirmedAccount = requireConfirmedAccount);
            });
        }

        public HttpClient CreateAccountClient()
        {
            var client = CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                BaseAddress = new Uri("https://localhost")
            });
            using var scope = Services.CreateScope();
            scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.EnsureCreated();
            return client;
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                connection.Dispose();
            }
        }
    }

    private sealed class CapturingEmailSender : IEmailSender
    {
        public string Recipient { get; private set; } = string.Empty;
        public string Body { get; private set; } = string.Empty;

        public Task SendEmailAsync(string email, string subject, string htmlMessage)
        {
            Recipient = email;
            Body = htmlMessage;
            return Task.CompletedTask;
        }
    }
}
