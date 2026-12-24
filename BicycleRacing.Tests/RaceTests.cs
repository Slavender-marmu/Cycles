using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using BicycleRacing.Database;
using BicycleRacing.Database.Entities;
using BicycleRacing.Database.Enums;
using BicycleRacing.Services;
using BicycleRacing.Services.Models.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BicycleRacing.Tests;

public partial class EnterAccountTests
{
    private sealed class RaceClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public async Task RaceSearchShowsDefaultsAndRestoresFiltersFromTheUrl()
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        var defaults = await client.GetStringAsync("/Races/Search");
        Assert.Contains("name=\"search\"", defaults);
        Assert.Contains("value=\"creationDate\" selected=\"selected\">Creation date</option>", defaults);
        Assert.Contains("value=\"hostingDate\">Hosting date</option>", defaults);
        Assert.Contains("value=\"lastUpdated\">Last updated</option>", defaults);
        Assert.Contains("value=\"participantCount\">Participant count</option>", defaults);
        Assert.DoesNotMatch("name=\"(difficulty|type)\"[^>]*checked", defaults);
        foreach (var level in new[] { "Beginner", "Intermediate", "Advanced", "Expert" })
            Assert.Contains(level, defaults);
        Assert.DoesNotMatch("name=\"joinable\"[^>]*checked", defaults);
        Assert.Matches("name=\"upcoming\"[^>]*checked", defaults);

        var filtered = await client.GetStringAsync(
            "/Races/Search?search=Spring+%26+Fall&orderBy=participantCount&difficulty=1&difficulty=4&type=2&type=3&joinable=true&upcoming=false");
        Assert.Contains("value=\"Spring &amp; Fall\"", filtered);
        Assert.Contains("value=\"participantCount\" selected=\"selected\"", filtered);
        var selectedTags = Regex.Matches(filtered, "name=\"(?:difficulty|type)\"[^>]*checked[^>]*>\\s*([^<]+)</label>")
            .Select(match => match.Groups[1].Value.Trim());
        Assert.Equal(new[] { "Beginner", "Expert", "Mountain Bike", "Gravel" }, selectedTags);
        Assert.Matches("name=\"joinable\"[^>]*checked", filtered);
        Assert.DoesNotMatch("name=\"upcoming\"[^>]*checked", filtered);
    }

    [Fact]
    public async Task FinalizationUsesUtcPublicationAndRegistrationBoundaries()
    {
        using var app = new AccountApplication();
        using var client = await SignedInRaceClientAsync(app);
        var raceFields = RaceFields();
        raceFields["StartDate"] = "2099-06-11T10:00";
        raceFields["EndDate"] = "2099-06-11T12:00";
        var created = await UploadRaceAsync(client, raceFields, ProfilePng);
        var path = created.Headers.Location!.OriginalString;
        var draft = await client.GetStringAsync(path);
        Assert.Contains("data-workspace-open=\"finalize\"", draft);
        Assert.DoesNotContain(">Publish</button>", draft);
        var fields = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = await ClubRequestTokenAsync(client),
            ["SchedulePublish"] = "true",
            ["RequestApproval"] = "true",
            ["RegistrationStartsUtc"] = "2099-06-10T12:00",
            ["RegistrationEndsUtc"] = "2099-06-10T13:00"
        };
        var invalid = await client.PostAsync(path + "/Publish", new FormUrlEncodedContent(fields));
        Assert.Contains("Choose a publish time.", await invalid.Content.ReadAsStringAsync());
        fields["PublishAtUtc"] = "2099-06-10T11:00";
        var result = await client.PostAsync(path + "/Publish", new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.Redirect, result.StatusCode);

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var race = await db.Races.SingleAsync();
        Assert.True(race.RequestApproval);
        var user = await db.Users.SingleAsync(u => u.Email == "rider@example.com");
        var clock = new RaceClock(new DateTimeOffset(2099, 6, 10, 10, 59, 0, TimeSpan.Zero));
        var service = new RaceService(db, clock);
        Assert.Null(await service.GetPreviewAsync(race.Id, null));
        Assert.Null(await service.GetBannerAsync(race.Id, null));
        Assert.Empty(await service.DiscoverAsync(user.Id));
        Assert.NotNull(await service.GetPreviewAsync(race.Id, user.Id));
        clock.Now = clock.Now.AddMinutes(1);
        Assert.NotNull(await service.GetPreviewAsync(race.Id, null));
        Assert.Single(await service.DiscoverAsync(null));
        Assert.Equal(ServiceActionResult.Conflict, await service.RegisterAsync(race.Id, user.Id));
        clock.Now = clock.Now.AddHours(2);
        Assert.Equal(ServiceActionResult.Conflict, await service.RegisterAsync(race.Id, user.Id));
        clock.Now = clock.Now.AddHours(-1);
        Assert.Equal(ServiceActionResult.Success, await service.RegisterAsync(race.Id, user.Id));
    }

    [Fact]
    public async Task OrganizerCanPublishADraftForEveryoneToFindAndView()
    {
        using var app = new AccountApplication();
        using var organizerClient = await SignedInRaceClientAsync(app);
        using var anonymous = app.CreateAccountClient();
        var fields = RaceFields();
        fields["Name"] = "Open road race";
        fields["StartDate"] = "2099-06-11T10:00";
        fields["EndDate"] = "2099-06-11T12:00";
        var created = await UploadRaceAsync(organizerClient, fields, ProfilePng);
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        var racePath = created.Headers.Location!.OriginalString;
        var publishPath = racePath + "/Publish";

        var draft = await organizerClient.GetStringAsync(racePath);
        Assert.Contains("Draft preview", draft);
        Assert.DoesNotContain("<footer", draft);
        Assert.Contains($"action=\"{publishPath}\"", draft);
        Assert.DoesNotContain("Open road race", await organizerClient.GetStringAsync("/Races"));
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync(racePath)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.PostAsync(publishPath, null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await organizerClient.PostAsync(publishPath, null)).StatusCode);

        await CreateOtherSettingsUserAsync(app);
        using var otherClient = app.CreateAccountClient();
        var login = LoginFields();
        login["Login.Email"] = "other@example.com";
        Assert.Equal(HttpStatusCode.Redirect, (await SubmitAsync(otherClient, login)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            await ClubPostAsync(otherClient, publishPath, await ClubRequestTokenAsync(otherClient)));

        using var scope = app.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var organizer = await database.Users.SingleAsync(user => user.Email == "rider@example.com");
        var draftRace = await database.Races.AsNoTracking().SingleAsync();
        Assert.Equal(RaceStatus.Draft, draftRace.Status);
        var club = new Club
        {
            Name = "Private cycling club",
            Memberships = [new ClubMembership { User = organizer, Role = ClubRole.Owner }]
        };
        var clubRace = new Race
        {
            Name = "Club-only race", Club = club, Organizers = [organizer],
            Status = RaceStatus.RegistrationOpen, StartDate = DateTimeOffset.UtcNow.AddDays(1)
        };
        database.Races.Add(clubRace);
        await database.SaveChangesAsync();

        var organizerToken = await ClubRequestTokenAsync(organizerClient);
        Assert.Equal(HttpStatusCode.Redirect, await ClubPostAsync(organizerClient, publishPath, organizerToken));
        Assert.Equal(HttpStatusCode.Redirect, await ClubPostAsync(organizerClient, publishPath, organizerToken));
        Assert.Equal(RaceStatus.Published, (await database.Races.AsNoTracking().SingleAsync(race => race.Id == draftRace.Id)).Status);

        var discovery = await anonymous.GetStringAsync("/Races");
        Assert.Contains("href=\"/Races/Search\"", discovery);
        Assert.Contains("<footer", discovery);
        Assert.Contains($"href=\"{racePath}\"", discovery);
        Assert.Contains("Open road race", discovery);
        Assert.DoesNotContain("Club-only race", discovery);
        Assert.DoesNotContain("Club-only race", await otherClient.GetStringAsync("/Races"));
        Assert.Contains("Club-only race", await organizerClient.GetStringAsync("/Races"));
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync($"/Race/{clubRace.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync($"/Race/{clubRace.Id}")).StatusCode);

        var preview = await anonymous.GetStringAsync(racePath);
        Assert.DoesNotContain("<footer", preview);
        Assert.Contains("Open road race", preview);
        Assert.Contains("Registration Open", preview);
        Assert.DoesNotContain("Draft preview", preview);
        Assert.DoesNotContain(publishPath, preview);
        Assert.Contains("Open road race", await otherClient.GetStringAsync(racePath));
        Assert.Equal(ProfilePng, await anonymous.GetByteArrayAsync(racePath + "/Banner"));
    }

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
    public async Task RaceOrganizerCanSaveThePreviewEditorAndReplaceItsBanner()
    {
        using var app = new AccountApplication();
        using var client = await SignedInRaceClientAsync(app);
        var fields = RaceFields();
        var created = await UploadRaceAsync(client, fields, ProfilePng);
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        var previewPath = created.Headers.Location!.OriginalString;
        var html = await client.GetStringAsync(previewPath);
        Assert.DoesNotContain("<legend>Schedule</legend>", html);
        Assert.DoesNotContain("race-time-help", html);
        Assert.Contains("data-workspace-open=\"edit\"", html);
        Assert.Contains("data-workspace-open=\"preview\"", html);
        Assert.Contains("aria-label=\"Preview\"", html);
        Assert.Contains($"action=\"{previewPath}/Edit\"", html);
        Assert.Contains($"value=\"{fields["Name"]}\"", html);
        Assert.Contains("Leave blank to keep the current banner.", html);

        fields["Name"] = "Updated race";
        fields["Category"] = ((int)RaceCategory.Gravel).ToString();
        fields["StartDate"] = "2026-12-10T11:45";
        fields.Remove("EndDate");
        fields["WhatDescription"] = "New route details";
        var saved = await SubmitPreviewEditorAsync(client, previewPath, fields);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        using var payload = JsonDocument.Parse(await saved.Content.ReadAsStringAsync());
        var raceUpdate = payload.RootElement.GetProperty("race");
        Assert.Equal("Updated race", raceUpdate.GetProperty("name").GetString());
        Assert.Equal("Gravel", raceUpdate.GetProperty("categoryLabel").GetString());
        Assert.Equal("Not set", raceUpdate.GetProperty("endDateLabel").GetString());
        Assert.Equal("New route details", raceUpdate.GetProperty("whatDescription").GetString());
        Assert.Equal(ProfilePng, await client.GetByteArrayAsync(previewPath + "/Banner"));
        Assert.Contains("New route details", await client.GetStringAsync(previewPath));

        var invalid = await SubmitPreviewEditorAsync(client, previewPath, fields, [1, 2, 3], "image/png");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        Assert.Contains("BannerImage", await invalid.Content.ReadAsStringAsync());
        Assert.Equal(ProfilePng, await client.GetByteArrayAsync(previewPath + "/Banner"));

        byte[] replacement = [0xff, 0xd8, 0xff, 0xd9];
        var updatedBanner = await SubmitPreviewEditorAsync(client, previewPath, fields, replacement, "image/jpeg");
        Assert.Equal(HttpStatusCode.OK, updatedBanner.StatusCode);
        using var bannerPayload = JsonDocument.Parse(await updatedBanner.Content.ReadAsStringAsync());
        var bannerUrl = bannerPayload.RootElement.GetProperty("race").GetProperty("bannerUrl").GetString();
        Assert.Contains("?version=", bannerUrl);
        Assert.Equal(replacement, await client.GetByteArrayAsync(bannerUrl));

        using var scope = app.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var race = await database.Races.Include(race => race.Organizers).SingleAsync();
        Assert.Equal("Updated race", race.Name);
        Assert.Equal(new DateTimeOffset(2026, 12, 10, 11, 45, 0, TimeSpan.Zero), race.StartDate);
        Assert.Null(race.EndDate);
        Assert.Equal(RaceStatus.Draft, race.Status);
        Assert.Single(race.Organizers);
        Assert.Single(await database.RaceBanners.ToListAsync());
    }

    [Fact]
    public async Task PublishedRaceMembersCanPreviewButOnlyAnOrganizerCanEdit()
    {
        using var app = new AccountApplication();
        using var organizerClient = await SignedInRaceClientAsync(app);
        await CreateOtherSettingsUserAsync(app);
        using var memberClient = app.CreateAccountClient();
        var login = LoginFields();
        login["Login.Email"] = "other@example.com";
        await SubmitAsync(memberClient, login);

        using var scope = app.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var organizer = await database.Users.SingleAsync(user => user.Email == "rider@example.com");
        var member = await database.Users.SingleAsync(user => user.Email == "other@example.com");
        var club = new Club
        {
            Name = "Road club",
            Memberships = [new ClubMembership { User = organizer, Role = ClubRole.Owner }, new ClubMembership { User = member }]
        };
        var race = new Race
        {
            Name = "Club race", Club = club, Organizers = [organizer],
            Status = RaceStatus.RegistrationOpen, StartDate = DateTimeOffset.UtcNow.AddDays(1)
        };
        database.Races.Add(race);
        await database.SaveChangesAsync();

        var previewPath = $"/Race/{race.Id}";
        Assert.DoesNotContain("data-workspace-open=\"edit\"", await memberClient.GetStringAsync(previewPath));
        Assert.Contains("data-workspace-open=\"edit\"", await organizerClient.GetStringAsync(previewPath));
        Assert.Equal(HttpStatusCode.BadRequest, (await organizerClient.PostAsync(previewPath + "/Edit",
            new FormUrlEncodedContent(RaceFields()))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SubmitPreviewEditorAsync(memberClient, previewPath, RaceFields(),
            tokenPage: "/Race/Edit")).StatusCode);
        Assert.Equal("Club race", (await database.Races.AsNoTracking().SingleAsync()).Name);
    }

    [Fact]
    public async Task RaceDescriptionPromptsAreTextareaPlaceholders()
    {
        using var app = new AccountApplication();
        using var client = await SignedInRaceClientAsync(app);
        var html = await client.GetStringAsync("/Race/Edit");
        Assert.Contains("enctype=\"multipart/form-data\"", html);
        Assert.Contains("name=\"BannerImage\"", html);
        Assert.Contains("<legend>Schedule</legend>", html);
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
            .Include(race => race.Registrations).SingleAsync();
        Assert.NotEqual(999, race.Id);
        Assert.Equal($"/Race/{race.Id}", response.Headers.Location?.OriginalString);
        Assert.Equal("Winter <Race>", race.Name);
        Assert.Equal(RaceCategory.MountainBike, race.Category);
        Assert.Equal(RaceStatus.Draft, race.Status);
        Assert.Equal(new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.Zero), race.StartDate);
        Assert.Equal(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero), race.EndDate);
        Assert.Equal("rider@example.com", Assert.Single(race.Organizers).Email);
        Assert.Empty(race.Registrations);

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

    private static async Task<HttpResponseMessage> SubmitPreviewEditorAsync(HttpClient client, string path,
        Dictionary<string, string> fields, byte[]? banner = null, string? contentType = null, string? tokenPage = null)
    {
        var html = await client.GetStringAsync(tokenPage ?? path);
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(WebUtility.HtmlDecode(Regex.Match(html,
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value)), "__RequestVerificationToken");
        foreach (var field in fields)
            form.Add(new StringContent(field.Value), field.Key);
        if (banner is not null)
        {
            var file = new ByteArrayContent(banner);
            file.Headers.ContentType = new MediaTypeHeaderValue(contentType!);
            form.Add(file, "BannerImage", "banner");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, path + "/Edit") { Content = form };
        request.Headers.Add("X-Requested-With", "XMLHttpRequest");
        return await client.SendAsync(request);
    }
}
