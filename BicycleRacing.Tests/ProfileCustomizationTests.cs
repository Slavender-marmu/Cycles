using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using BicycleRacing.Database;
using BicycleRacing.Database.Entities;
using BicycleRacing.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BicycleRacing.Tests;

public partial class EnterAccountTests
{
    private static readonly byte[] ProfilePng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aB1sAAAAASUVORK5CYII=");

    [Fact]
    public async Task CustomizationPersistsBioAndImagesAndReturnsUpdatedProfile()
    {
        using var app = new AccountApplication();
        using var client = await SignedInSettingsClientAsync(app);
        var response = await UploadCustomizationAsync(client, new()
        {
            ["Customization.DisplayName"] = "Mountain Rider",
            ["Customization.Bio"] = "Bikes, hills, and coffee.\n<script>not markup</script>"
        }, ("Customization.ProfilePicture", ProfilePng), ("Customization.BannerImage", ProfilePng));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var profile = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("profile");
        Assert.Equal("Mountain Rider", profile.GetProperty("name").GetString());
        foreach (var property in new[] { "avatarUrl", "bannerUrl" })
        {
            var image = await client.GetAsync(profile.GetProperty(property).GetString());
            Assert.Equal(HttpStatusCode.OK, image.StatusCode);
            Assert.Equal("image/png", image.Content.Headers.ContentType?.MediaType);
            Assert.Equal(ProfilePng, await image.Content.ReadAsByteArrayAsync());
            Assert.Contains("nosniff", image.Headers.GetValues("X-Content-Type-Options"));
        }
        var html = await client.GetStringAsync(SettingsUrl);
        Assert.Contains("Mountain Rider", html);
        Assert.Contains("&lt;script&gt;not markup&lt;/script&gt;", html);
        Assert.DoesNotContain("<script>not markup</script>", html);
        using var scope = app.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(2, await database.ProfileImages.CountAsync());
        Assert.Equal("Bikes, hills, and coffee.\n<script>not markup</script>", (await database.Users.SingleAsync()).Bio);
    }

    [Fact]
    public async Task InvalidImageDoesNotSaveTextOrTheOtherImage()
    {
        using var app = new AccountApplication();
        using var client = await SignedInSettingsClientAsync(app);
        var response = await UploadCustomizationAsync(client, new()
        {
            ["Customization.DisplayName"] = "Must not persist", ["Customization.Bio"] = "Nor this bio"
        }, ("Customization.ProfilePicture", ProfilePng), ("Customization.BannerImage", Encoding.UTF8.GetBytes("<svg onload='alert(1)'></svg>")));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.NotEmpty(body.GetProperty("errors").GetProperty("Customization.BannerImage").EnumerateArray());
        using var scope = app.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Empty(await database.ProfileImages.ToListAsync());
        var user = await database.Users.SingleAsync();
        Assert.Null(user.DisplayName);
        Assert.Null(user.Bio);
    }

    [Fact]
    public async Task ExistingImagesSurviveTextEditsAndCanBeRemovedIndividually()
    {
        using var app = new AccountApplication();
        using var client = await SignedInSettingsClientAsync(app);
        var original = await UploadCustomizationAsync(client, new(),
            ("Customization.ProfilePicture", ProfilePng), ("Customization.BannerImage", ProfilePng));
        Assert.Equal(HttpStatusCode.OK, original.StatusCode);
        var originalProfile = (await original.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("profile");
        var saved = await SubmitSettingsAsync(client, "Customization", new() { ["Customization.Bio"] = "Just a text edit" });
        var savedProfile = (await saved.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("profile");
        Assert.Equal(originalProfile.GetProperty("avatarUrl").GetString(), savedProfile.GetProperty("avatarUrl").GetString());
        Assert.Equal(originalProfile.GetProperty("bannerUrl").GetString(), savedProfile.GetProperty("bannerUrl").GetString());

        var removed = await SubmitSettingsAsync(client, "Customization", new() { ["Customization.RemoveProfilePicture"] = "true" });
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        var removedProfile = (await removed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("profile");
        Assert.Equal(JsonValueKind.Null, removedProfile.GetProperty("avatarUrl").ValueKind);
        Assert.Equal(originalProfile.GetProperty("bannerUrl").GetString(), removedProfile.GetProperty("bannerUrl").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(originalProfile.GetProperty("avatarUrl").GetString())).StatusCode);
        using var scope = app.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal("banner", (await database.ProfileImages.SingleAsync()).Kind);
        database.Users.Remove(await database.Users.SingleAsync());
        await database.SaveChangesAsync();
        Assert.Empty(await database.ProfileImages.ToListAsync());
    }

    [Fact]
    public async Task ProfileImagesUseTheSignedInOwnerAndRejectInvalidKinds()
    {
        using var app = new AccountApplication();
        using var owner = await SignedInSettingsClientAsync(app);
        var saved = await UploadCustomizationAsync(owner, new(), ("Customization.ProfilePicture", ProfilePng));
        var imageUrl = (await saved.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("profile").GetProperty("avatarUrl").GetString();
        await CreateOtherSettingsUserAsync(app);
        using var other = app.CreateAccountClient();
        var login = LoginFields();
        login["Login.Email"] = "other@example.com";
        Assert.Equal(HttpStatusCode.Redirect, (await SubmitAsync(other, login)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(imageUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync(SettingsUrl + "?handler=ProfileImage&kind=../avatar")).StatusCode);
        using var anonymous = app.CreateAccountClient();
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync(imageUrl)).StatusCode);
    }

    [Fact]
    public async Task BioLengthAndOversizedUploadsAreRejected()
    {
        using var app = new AccountApplication();
        using var client = await SignedInSettingsClientAsync(app);
        var response = await SubmitSettingsAsync(client, "Customization", new() { ["Customization.Bio"] = new string('b', 161) });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var oversized = new byte[ProfileImageService.MaxImageBytes + 1];
        ProfilePng.CopyTo(oversized, 0);
        response = await UploadCustomizationAsync(client, new(), ("Customization.ProfilePicture", oversized));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        using var scope = app.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Null((await database.Users.SingleAsync()).Bio);
        Assert.Empty(await database.ProfileImages.ToListAsync());
    }

    private static async Task<HttpResponseMessage> UploadCustomizationAsync(HttpClient client, Dictionary<string, string> fields,
        params (string Field, byte[] Data)[] files)
    {
        var html = await client.GetStringAsync(SettingsUrl);
        using var content = new MultipartFormDataContent();
        content.Add(new StringContent(WebUtility.HtmlDecode(Regex.Match(html,
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value)), "__RequestVerificationToken");
        foreach (var field in fields) content.Add(new StringContent(field.Value), field.Key);
        foreach (var file in files)
        {
            var bytes = new ByteArrayContent(file.Data);
            // Content type and filename are intentionally untrusted; inspect the bytes on the server.
            bytes.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            content.Add(bytes, file.Field, "image.dat");
        }
        using var request = new HttpRequestMessage(HttpMethod.Post, SettingsUrl + "?handler=Customization") { Content = content };
        request.Headers.Add("X-Requested-With", "XMLHttpRequest");
        return await client.SendAsync(request);
    }
}
