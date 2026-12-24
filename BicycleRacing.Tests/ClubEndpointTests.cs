using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using BicycleRacing.Database;
using BicycleRacing.Database.Entities;
using BicycleRacing.Database.Enums;
using BicycleRacing.Services.Models.Dtos;
using BicycleRacing.Services.Models.Requests;
using BicycleRacing.Services.Models.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BicycleRacing.Tests;

public partial class EnterAccountTests
{
    [Fact]
    public async Task ClubDirectoryAndMembershipRespectRosterAccess()
    {
        using var app = new AccountApplication();
        using var rider = await SignedInRaceClientAsync(app);
        using var anonymous = app.CreateAccountClient();
        using var scope = app.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var club = new Club { Name = "Road riders" };
        var owner = new User { UserName = "club_owner", DisplayName = "Club owner" };
        club.Memberships.Add(new ClubMembership { User = owner, Role = ClubRole.Owner });
        database.Clubs.Add(club);
        await database.SaveChangesAsync();
        var path = $"/Clubs/{club.Id}";

        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync("/Clubs")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync("/Clubs/Browse")).StatusCode);
        var directoryPage = await rider.GetStringAsync("/Clubs/Browse");
        Assert.Contains($"href=\"{path}/Page\"", directoryPage);
        Assert.Contains("action=\"/Friends\"", directoryPage);
        var summary = Assert.Single((await rider.GetFromJsonAsync<List<ClubSummaryDto>>("/Clubs"))!);
        Assert.Equal(club.Id, summary.Id);
        Assert.Null(summary.MyRole);
        Assert.Equal(HttpStatusCode.NotFound, (await rider.GetAsync(path + "/Members")).StatusCode);
        var previewPage = await rider.GetStringAsync(path + "/Page");
        Assert.Contains("Join club", previewPage);
        Assert.DoesNotContain("data-club-chat", previewPage);
        Assert.Equal(HttpStatusCode.BadRequest, (await rider.PostAsync(path + "/Join", null)).StatusCode);

        var token = await ClubRequestTokenAsync(rider);
        Assert.Equal(HttpStatusCode.NoContent, await ClubPostAsync(rider, path + "/Join", token));
        Assert.Equal(HttpStatusCode.NoContent, await ClubPostAsync(rider, path + "/Join", token));
        var details = (await rider.GetFromJsonAsync<ClubSummaryDto>(path))!;
        Assert.Equal(ClubRole.Member, details.MyRole);
        Assert.Equal(2, details.MemberCount);
        var roster = (await rider.GetFromJsonAsync<List<ClubMemberDto>>(path + "/Members"))!;
        Assert.Equal("Club owner", roster[0].DisplayName);
        Assert.Equal(owner.Id, roster[0].UserId);
        var memberPage = await rider.GetStringAsync(path + "/Page");
        Assert.Contains("Leave club", memberPage);
        Assert.Contains("data-club-chat", memberPage);
        Assert.Contains("action=\"/Friends\"", memberPage);
        Assert.Contains(owner.Id, memberPage);
        Assert.DoesNotContain("Publish a draft", memberPage);

        Assert.Equal(HttpStatusCode.NoContent, await ClubPostAsync(rider, path + "/Leave", token));
        Assert.Equal(HttpStatusCode.NoContent, await ClubPostAsync(rider, path + "/Leave", token));
        Assert.Equal(HttpStatusCode.NotFound, (await rider.GetAsync(path + "/Members")).StatusCode);
    }

    [Fact]
    public async Task ClubChatPagesInOrderAndRequiresCurrentMembership()
    {
        using var app = new AccountApplication();
        using var rider = await SignedInRaceClientAsync(app);
        using var scope = app.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var me = await database.Users.SingleAsync();
        var club = new Club { Name = "Road riders", Memberships = [new ClubMembership { UserId = me.Id }] };
        database.ClubMessages.AddRange(Enumerable.Range(1, 55).Select(number => new ClubMessage
        {
            Club = club,
            AuthorId = me.Id,
            Text = $"Message {number}"
        }));
        await database.SaveChangesAsync();
        var token = await ClubRequestTokenAsync(rider);
        var path = $"/Clubs/{club.Id}/Chat";

        var latest = (await rider.GetFromJsonAsync<ClubChatPageResult>(path))!;
        Assert.Equal(50, latest.Messages.Count);
        Assert.True(latest.HasMore);
        Assert.Equal("Message 6", latest.Messages[0].Text);
        var older = (await rider.GetFromJsonAsync<ClubChatPageResult>(path + $"?before={latest.Messages[0].Id}"))!;
        Assert.False(older.HasMore);
        Assert.Equal("Message 1", older.Messages[0].Text);
        Assert.Equal("Message 5", older.Messages[^1].Text);
        Assert.Equal(HttpStatusCode.BadRequest, (await rider.GetAsync(path + "?after=1&before=2")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, await ClubPostAsync(rider, path, token, "text", "   "));
        Assert.Equal(HttpStatusCode.BadRequest, await ClubPostAsync(rider, path, token, "text", new string('a', 2001)));
        Assert.Equal(HttpStatusCode.NoContent, await ClubPostAsync(rider, path, token, "text", "  <Ready to ride?>  "));

        var updates = (await rider.GetFromJsonAsync<ClubChatPageResult>(path + $"?after={latest.Messages[^1].Id}"))!;
        Assert.Equal("<Ready to ride?>", Assert.Single(updates.Messages).Text);
        Assert.Equal(HttpStatusCode.NoContent, await ClubPostAsync(rider, $"/Clubs/{club.Id}/Leave", token));
        Assert.Equal(HttpStatusCode.NotFound, (await rider.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, await ClubPostAsync(rider, path, token, "text", "Still here?"));
    }

    [Fact]
    public async Task ClubRacePublishesRegistersAndRecordsStandingsWithRoleAndTimeChecks()
    {
        using var app = new AccountApplication();
        using var owner = await SignedInRaceClientAsync(app);
        await CreateOtherSettingsUserAsync(app);
        using var rider = app.CreateAccountClient();
        var riderLogin = LoginFields();
        riderLogin["Login.Email"] = "other@example.com";
        Assert.Equal(HttpStatusCode.Redirect, (await SubmitAsync(rider, riderLogin)).StatusCode);
        var ownerToken = await ClubRequestTokenAsync(owner);
        var riderToken = await ClubRequestTokenAsync(rider);
        using var scope = app.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var organizer = await database.Users.SingleAsync(user => user.Email == "rider@example.com");
        var entrant = await database.Users.SingleAsync(user => user.Email == "other@example.com");
        var club = new Club
        {
            Name = "Road riders",
            Memberships = [new ClubMembership { UserId = organizer.Id, Role = ClubRole.Owner }]
        };
        var race = new Race { Name = "Club race", StartDate = DateTimeOffset.UtcNow.AddDays(1), Organizers = [organizer, entrant] };
        database.AddRange(club, new RaceBanner { Race = race, Data = ProfilePng, ContentType = "image/png" });
        await database.SaveChangesAsync();
        var clubPath = $"/Clubs/{club.Id}";
        var racePath = $"/Race/{race.Id}";
        var clubId = club.Id.ToString();

        Assert.Equal(HttpStatusCode.Conflict, await ClubPostAsync(owner, clubPath + "/Leave", ownerToken));
        Assert.Empty((await owner.GetFromJsonAsync<List<ClubRaceSummaryDto>>(clubPath + "/Races"))!);
        var ownerPage = await owner.GetStringAsync(clubPath + "/Page");
        Assert.Contains($"action=\"{racePath}/PublishToClub\"", ownerPage);
        Assert.Equal(HttpStatusCode.Forbidden, await ClubPostAsync(rider, racePath + "/PublishToClub", riderToken, "clubId", clubId));
        race.Organizers.Remove(entrant);
        await database.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.NoContent, await ClubPostAsync(owner, racePath + "/PublishToClub", ownerToken, "clubId", clubId));
        Assert.Equal(HttpStatusCode.NotFound, (await rider.GetAsync(racePath + "/Banner")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, await ClubPostAsync(rider, racePath + "/Register", riderToken));
        Assert.Equal(HttpStatusCode.NoContent, await ClubPostAsync(rider, clubPath + "/Join", riderToken));
        Assert.Equal(HttpStatusCode.OK, (await rider.GetAsync(racePath)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await rider.GetAsync(racePath + "/Banner")).StatusCode);
        Assert.True(Assert.Single((await rider.GetFromJsonAsync<List<ClubRaceSummaryDto>>(clubPath + "/Races"))!).CanRegister);
        Assert.Equal(HttpStatusCode.NoContent, await ClubPostAsync(rider, racePath + "/Register", riderToken));
        Assert.Equal(HttpStatusCode.NoContent, await ClubPostAsync(rider, racePath + "/Register", riderToken));
        var registered = (await owner.GetFromJsonAsync<List<RaceEntrantDto>>(racePath + "/Entrants"))!;
        Assert.Equal(entrant.Id, Assert.Single(registered).UserId);
        var riderRace = Assert.Single((await rider.GetFromJsonAsync<JsonElement[]>(clubPath + "/Races"))!);
        Assert.True(riderRace.GetProperty("isRegistered").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await rider.GetAsync(racePath + "/Entrants")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await rider.GetAsync(racePath + "/Standings")).StatusCode);

        var result = new RaceResultRequest(entrant.Id, TimeSpan.FromMinutes(45));
        Assert.Equal(HttpStatusCode.Conflict, await PostClubResultsAsync(owner, racePath, ownerToken, result));
        race.StartDate = DateTimeOffset.UtcNow.AddHours(-1);
        await database.SaveChangesAsync();
        var closed = Assert.Single((await owner.GetFromJsonAsync<List<ClubRaceSummaryDto>>(clubPath + "/Races"))!);
        Assert.Equal(RaceStatus.InProgress, closed.Status);
        Assert.False(closed.CanRegister);
        Assert.False(closed.IsRegistered);
        Assert.Equal(HttpStatusCode.Conflict, await ClubPostAsync(owner, racePath + "/Register", ownerToken));
        var toolsPage = await owner.GetStringAsync(racePath + "/ClubTools");
        Assert.Contains($"action=\"{racePath}/Results\"", toolsPage);
        Assert.Contains(entrant.Id, toolsPage);
        var riderTools = await rider.GetStringAsync(racePath + "/ClubTools");
        Assert.DoesNotContain("data-result-form", riderTools);
        Assert.Equal(HttpStatusCode.NotFound, await PostClubResultsAsync(rider, racePath, riderToken, result));
        Assert.Equal(HttpStatusCode.BadRequest, await PostClubResultsAsync(owner, racePath, ownerToken, result with { Time = null }));
        Assert.Equal(HttpStatusCode.BadRequest, await PostClubResultsAsync(owner, racePath, ownerToken, result with { UserId = organizer.Id }));
        Assert.Equal(HttpStatusCode.NoContent, await PostClubResultsAsync(owner, racePath, ownerToken, result));
        var standings = (await rider.GetFromJsonAsync<List<RaceStandingDto>>(racePath + "/Standings"))!;
        Assert.Equal(result.Time, Assert.Single(standings).Time);
        Assert.Equal(1, standings[0].Placement);
        Assert.Null(standings[0].UserId);
        using var anonymous = app.CreateAccountClient();
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync(racePath + "/Standings")).StatusCode);
        var standingsPage = await rider.GetStringAsync(racePath + "/ClubTools");
        Assert.Contains("Standings", standingsPage);
        Assert.Contains("00:45:00", standingsPage);
        Assert.Equal(HttpStatusCode.NoContent, await PostClubResultsAsync(owner, racePath, ownerToken, result));
        Assert.Single(await database.Scores.AsNoTracking().ToListAsync());
    }

    private static async Task<string> ClubRequestTokenAsync(HttpClient client)
    {
        var html = await client.GetStringAsync("/Race/Edit");
        return WebUtility.HtmlDecode(Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
    }

    private static async Task<HttpStatusCode> ClubPostAsync(HttpClient client, string path, string token,
        string? field = null, string? value = null)
    {
        var fields = new Dictionary<string, string> { ["__RequestVerificationToken"] = token };
        if (field is not null) fields.Add(field, value!);
        using var response = await client.PostAsync(path, new FormUrlEncodedContent(fields));
        return response.StatusCode;
    }

    private static async Task<HttpStatusCode> PostClubResultsAsync(HttpClient client, string racePath, string token,
        RaceResultRequest result)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, racePath + "/Results")
        {
            Content = JsonContent.Create(new[] { result })
        };
        request.Headers.Add("RequestVerificationToken", token);
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }
}
