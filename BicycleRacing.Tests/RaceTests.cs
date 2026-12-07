using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using BicycleRacing.Database;
using BicycleRacing.Database.Enums;
using BicycleRacing.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BicycleRacing.Tests;

public partial class EnterAccountTests
{
    [Fact]
    public async Task RaceBannerAndFourDescriptionsPersistAndRenderInTheirOwnPanels()
    {
        using var app = new AccountApplication();
        using var client = await SignedInRaceClientAsync(app);
        var fields = RaceFields();
        foreach (var question in new[] { "What", "Who", "Where", "When" })
            fields[question + "Description"] = $"{question} details\n<script>plain text</script>";
        var response = await UploadRaceAsync(client, fields, ProfilePng);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var html = await client.GetStringAsync(response.Headers.Location);
        using var scope = app.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var race = await database.Races.SingleAsync();
        Assert.Equal(fields["WhatDescription"], race.WhatDescription);
        Assert.Equal(fields["WhoDescription"], race.WhoDescription);
        Assert.Equal(fields["WhereDescription"], race.WhereDescription);
        Assert.Equal(fields["WhenDescription"], race.WhenDescription);
        var saved = await database.RaceBanners.SingleAsync();
        Assert.Equal(race.Id, saved.RaceId);
        Assert.Equal(ProfilePng, saved.Data);
        Assert.Equal("image/png", saved.ContentType);
        Assert.Equal(RaceStatus.Draft, race.Status);

        Assert.Contains($"src=\"/Race/{race.Id}/Banner\"", html);
        Assert.Contains("race-page.css", html);
        Assert.Contains("race-page.js", html);
        Assert.DoesNotContain("profile-avatar", html);
        Assert.DoesNotContain("profile-handle", html);
        Assert.Contains("race-tag", html);
        Assert.True(html.IndexOf("id=\"race-title\"", StringComparison.Ordinal)
            < html.IndexOf("class=\"race-tags\"", StringComparison.Ordinal));
        foreach (var question in new[] { "what", "who", "where", "when" })
        {
            var panel = Regex.Match(html, $"<section id=\"race-{question}-panel\".*?</section>", RegexOptions.Singleline).Value;
            Assert.Contains("&lt;script&gt;plain text&lt;/script&gt;", panel);
            Assert.DoesNotContain("<script>plain text</script>", panel);
            Assert.Contains($"aria-controls=\"race-{question}-panel\"", html);
        }
        var banner = await client.GetAsync($"/Race/{race.Id}/Banner");
        Assert.Equal(HttpStatusCode.OK, banner.StatusCode);
        Assert.Equal("image/png", banner.Content.Headers.ContentType?.MediaType);
        Assert.Equal(ProfilePng, await banner.Content.ReadAsByteArrayAsync());
        Assert.Contains("nosniff", banner.Headers.GetValues("X-Content-Type-Options"));
        Assert.Contains("no-store", banner.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task RaceDescriptionPromptsAreTextareaPlaceholders()
    {
        using var app = new AccountApplication();
        using var client = await SignedInRaceClientAsync(app);
        var html = await client.GetStringAsync("/Race/Edit");
        Assert.Contains("enctype=\"multipart/form-data\"", html);
        Assert.Contains("name=\"BannerImage\"", html);
        foreach (var question in new[] { "What", "Who", "Where", "When" })
        {
            var textarea = Regex.Match(html, $"<textarea[^>]*name=\"{question}Description\"[^>]*>").Value;
            Assert.Contains("placeholder=\"", textarea);
            Assert.Contains("data-val-length-max=\"4000\"", textarea);
        }
        Assert.Contains("placeholder=\"When is the race? Include dates and exact meeting times.\"", html);
        Assert.DoesNotContain("id=\"race-description-help\"", html);
    }

    [Theory]
    [InlineData("WhatDescription")]
    [InlineData("WhoDescription")]
    [InlineData("WhereDescription")]
    [InlineData("WhenDescription")]
    public async Task RaceDescriptionsEnforceLengthWithoutSavingBannerOrRace(string field)
    {
        using var app = new AccountApplication();
        using var client = await SignedInRaceClientAsync(app);
        var fields = RaceFields();
        fields[field] = new string('x', 4001);
        var response = await UploadRaceAsync(client, fields, ProfilePng);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("maximum length", await response.Content.ReadAsStringAsync());
        using var scope = app.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Empty(await database.Races.ToListAsync());
        Assert.Empty(await database.RaceBanners.ToListAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RaceBannerRejectsInvalidBytesAndOversizedFilesWithoutCreatingDraft(bool oversized)
    {
        using var app = new AccountApplication();
        using var client = await SignedInRaceClientAsync(app);
        var fields = RaceFields();
        fields["WhatDescription"] = "Do not save this description.";
        var data = oversized ? new byte[ImageUploadReader.MaxImageBytes + 1] : Encoding.UTF8.GetBytes("<svg onload='alert(1)'></svg>");
        if (oversized) ProfilePng.CopyTo(data, 0);
        var response = await UploadRaceAsync(client, fields, data);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains(oversized ? "up to 4 MB" : "Choose a PNG, JPEG, or WebP image.", html);
        Assert.Matches("<span[^>]*field-validation-error[^>]*data-valmsg-for=\"BannerImage\"", html);
        Assert.Contains(fields["WhatDescription"], html);
        using var scope = app.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Empty(await database.Races.ToListAsync());
        Assert.Empty(await database.RaceBanners.ToListAsync());
    }

    [Fact]
    public async Task RaceBannerRequiresAnOrganizerAndIsDeletedWithItsRace()
    {
        using var app = new AccountApplication();
        using var owner = await SignedInRaceClientAsync(app);
        var response = await UploadRaceAsync(owner, RaceFields(), ProfilePng);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var imageUrl = response.Headers.Location!.OriginalString + "/Banner";
        await CreateOtherSettingsUserAsync(app);
        using var other = app.CreateAccountClient();
        var login = LoginFields();
        login["Login.Email"] = "other@example.com";
        await SubmitAsync(other, login);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(imageUrl)).StatusCode);
        using var anonymous = app.CreateAccountClient();
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync(imageUrl)).StatusCode);

        using var scope = app.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var race = await database.Races.Include(race => race.Organizers).SingleAsync();
        race.Organizers.Add(await database.Users.SingleAsync(user => user.Email == "other@example.com"));
        await database.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.OK, (await other.GetAsync(imageUrl)).StatusCode);
        database.Races.Remove(race);
        await database.SaveChangesAsync();
        Assert.Empty(await database.RaceBanners.ToListAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync(imageUrl)).StatusCode);
    }

    [Fact]
    public async Task RaceCreationPersistsDraftAndOrganizerThenRedirectsToPreviewAndAppearsOnHome()
    {
        using var app = new AccountApplication();
        using var client = await SignedInRaceClientAsync(app);
        var fields = RaceFields();
        fields["Name"] = "  Winter <Race>  ";
        fields["Id"] = "999";
        fields["Status"] = nameof(RaceStatus.RegistrationOpen);
        fields["Organizers[0].Id"] = "someone-else";
        fields["Participants[0].Id"] = "someone-else";
        var response = await SubmitRaceAsync(client, fields);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        using var scope = app.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var race = await database.Races.Include(race => race.Organizers)
            .Include(race => race.Participants).SingleAsync();
        Assert.NotEqual(999, race.Id);
        Assert.Equal($"/Race/{race.Id}", response.Headers.Location?.OriginalString);
        Assert.Equal("Winter <Race>", race.Name);
        Assert.Equal(RaceCategory.MountainBike, race.Category);
        Assert.Equal(RaceStatus.Draft, race.Status);
        Assert.Equal(new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.Zero), race.StartDate);
        Assert.Equal(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero), race.EndDate);
        Assert.Equal("rider@example.com", Assert.Single(race.Organizers).Email);
        Assert.Empty(race.Participants);

        var preview = await client.GetAsync(response.Headers.Location);
        var html = await preview.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        Assert.Contains("Winter &lt;Race&gt;", html);
        Assert.Contains("Mountain Bike", html);
        Assert.Contains("Draft", html);
        Assert.Contains("10 Dec 2026, 10:00", html);
        Assert.Contains("10 Dec 2026, 12:00", html);
        Assert.Contains("no-store", preview.Headers.CacheControl?.ToString());

        var home = await client.GetAsync("/");
        html = await home.Content.ReadAsStringAsync();
        Assert.Contains($"href=\"/Race/{race.Id}\"", html);
        Assert.Contains("Winter &lt;Race&gt;", html);
        Assert.Contains("no-store", home.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task RaceFormHasValidatedFieldsAndSupportsAnOptionalEndDate()
    {
        using var app = new AccountApplication();
        using var client = await SignedInRaceClientAsync(app);
        var html = await client.GetStringAsync("/Race/Edit");
        Assert.Contains("action=\"/Race/Edit\"", html);
        foreach (var field in new[] { "Name", "Category", "StartDate", "EndDate" })
            Assert.Contains($"name=\"{field}\"", html);
        Assert.Contains("Mountain Bike", html);
        Assert.Contains("__RequestVerificationToken", html);
        Assert.Contains("UTC", html);

        var fields = RaceFields();
        fields.Remove("EndDate");
        var response = await SubmitRaceAsync(client, fields);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        using var scope = app.Services.CreateScope();
        var race = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Races.SingleAsync();
        Assert.Null(race.EndDate);
        Assert.Contains("Not set", await client.GetStringAsync(response.Headers.Location));
    }

    [Theory]
    [InlineData("Name", "", "required")]
    [InlineData("Name", "   ", "required")]
    [InlineData("Category", "999", "invalid")]
    [InlineData("Category", "not-a-category", "not valid")]
    [InlineData("StartDate", "", "required")]
    [InlineData("StartDate", "not-a-date", "not valid")]
    [InlineData("EndDate", "not-a-date", "not valid")]
    [InlineData("EndDate", "2026-12-09T12:00", "on or after")]
    public async Task RaceInvalidFieldsShowErrorsAndDoNotCreateRace(string field, string value, string expectedError)
    {
        using var app = new AccountApplication();
        using var client = await SignedInRaceClientAsync(app);
        var fields = RaceFields();
        fields[field] = value;
        var response = await SubmitRaceAsync(client, fields);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(expectedError, html);
        Assert.Matches($"<span[^>]*field-validation-error[^>]*data-valmsg-for=\"{field}\"", html);
        using var scope = app.Services.CreateScope();
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Races.ToListAsync());
    }

    [Fact]
    public async Task RaceNameCannotExceedTheDatabaseLimit()
    {
        using var app = new AccountApplication();
        using var client = await SignedInRaceClientAsync(app);
        var fields = RaceFields();
        fields["Name"] = new string('r', 201);
        var response = await SubmitRaceAsync(client, fields);
        Assert.Contains("maximum length", await response.Content.ReadAsStringAsync());
        using var scope = app.Services.CreateScope();
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Races.ToListAsync());
    }

    [Fact]
    public async Task RaceCreationRequiresAuthenticationAndAntiforgery()
    {
        using var app = new AccountApplication();
        using (var anonymous = app.CreateAccountClient())
        {
            foreach (var path in new[] { "/Race/Edit", "/Race/1" })
            {
                var response = await anonymous.GetAsync(path);
                Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
                Assert.Equal("/enter-account", response.Headers.Location?.AbsolutePath);
            }
            Assert.Equal(HttpStatusCode.Redirect, (await anonymous.PostAsync("/Race/Edit",
                new FormUrlEncodedContent(RaceFields()))).StatusCode);
        }

        using var client = await SignedInRaceClientAsync(app);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/Race/Edit",
            new FormUrlEncodedContent(RaceFields()))).StatusCode);
        using var scope = app.Services.CreateScope();
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Races.ToListAsync());
    }

    [Fact]
    public async Task RaceDraftsAreOnlyListedAndPreviewedByOrganizers()
    {
        using var app = new AccountApplication();
        using var owner = await SignedInRaceClientAsync(app);
        var created = await SubmitRaceAsync(owner, RaceFields());
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        await CreateOtherSettingsUserAsync(app);
        using var other = app.CreateAccountClient();
        var login = LoginFields();
        login["Login.Email"] = "other@example.com";
        Assert.Equal(HttpStatusCode.Redirect, (await SubmitAsync(other, login)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(created.Headers.Location)).StatusCode);
        Assert.DoesNotContain("Winter race", await other.GetStringAsync("/"));
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync("/Race/999")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync("/Race/not-an-id")).StatusCode);

        using var anonymous = app.CreateAccountClient();
        var html = await anonymous.GetStringAsync("/");
        Assert.DoesNotContain("Winter race", html);
        Assert.Contains("href=\"/Race/Edit\"", html);

        using (var scope = app.Services.CreateScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var race = await database.Races.Include(race => race.Organizers).SingleAsync();
            race.Organizers.Add(await database.Users.SingleAsync(user => user.Email == "other@example.com"));
            await database.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.OK, (await other.GetAsync(created.Headers.Location)).StatusCode);
        Assert.Contains("Winter race", await other.GetStringAsync("/"));
    }

    [Fact]
    public async Task RaceTemporaryHomeListingOnlyIncludesDrafts()
    {
        using var app = new AccountApplication();
        using var client = await SignedInRaceClientAsync(app);
        await SubmitRaceAsync(client, RaceFields());
        using (var scope = app.Services.CreateScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var race = await database.Races.SingleAsync();
            race.Status = RaceStatus.Scheduled;
            await database.SaveChangesAsync();
        }
        Assert.DoesNotContain("Winter race", await client.GetStringAsync("/"));
    }

    private static Dictionary<string, string> RaceFields() => new()
    {
        ["Name"] = "Winter race",
        ["Category"] = "2",
        ["StartDate"] = "2026-12-10T10:00",
        ["EndDate"] = "2026-12-10T12:00"
    };

    private static async Task<HttpClient> SignedInRaceClientAsync(AccountApplication app)
    {
        var client = app.CreateAccountClient();
        await CreateUserAsync(app, confirmed: true);
        Assert.Equal(HttpStatusCode.Redirect, (await SubmitAsync(client, LoginFields())).StatusCode);
        return client;
    }

    private static async Task<HttpResponseMessage> SubmitRaceAsync(HttpClient client, Dictionary<string, string> fields)
    {
        var html = await client.GetStringAsync("/Race/Edit");
        fields["__RequestVerificationToken"] = WebUtility.HtmlDecode(Regex.Match(html,
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
        return await client.PostAsync("/Race/Edit", new FormUrlEncodedContent(fields));
    }

    private static async Task<HttpResponseMessage> UploadRaceAsync(HttpClient client, Dictionary<string, string> fields, byte[] banner)
    {
        var html = await client.GetStringAsync("/Race/Edit");
        using var content = new MultipartFormDataContent();
        content.Add(new StringContent(WebUtility.HtmlDecode(Regex.Match(html,
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value)), "__RequestVerificationToken");
        foreach (var field in fields) content.Add(new StringContent(field.Value), field.Key);
        var bytes = new ByteArrayContent(banner);
        // Verify the server detects the format instead of trusting the filename or MIME type.
        bytes.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        content.Add(bytes, "BannerImage", "banner.dat");
        return await client.PostAsync("/Race/Edit", content);
    }
}
