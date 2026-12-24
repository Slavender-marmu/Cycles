using System.Net;
using BicycleRacing.Database;
using BicycleRacing.Database.Entities;
using BicycleRacing.Database.Enums;
using BicycleRacing.Services;
using BicycleRacing.Services.Models.Requests;
using BicycleRacing.Services.Models.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BicycleRacing.Tests;

public partial class EnterAccountTests
{
    [Fact]
    public async Task RegistrationWithoutADeadlineStopsAtStartAndAbandonmentPreservesWithdrawal()
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var clock = new RaceClock(DateTimeOffset.UtcNow);
        var service = new RaceService(db, clock);
        var owner = new User { Id = "owner" };
        var race = new Race { Name = "Open", Status = RaceStatus.Published,
            StartDate = clock.Now.AddHours(1), Organizers = [owner] };
        var second = new Race { Name = "Later", Status = RaceStatus.Published,
            StartDate = clock.Now.AddDays(1), Organizers = [owner] };
        db.AddRange(race, second, new User { Id = "rider" });
        await db.SaveChangesAsync();
        Assert.Equal(ServiceActionResult.Success, await service.RegisterAsync(second.Id, "rider"));
        clock.Now = race.StartDate;
        Assert.Equal(ServiceActionResult.Conflict, await service.RegisterAsync(race.Id, "rider"));
        Assert.Equal(ServiceActionResult.Success, await service.TransitionAsync(race.Id, owner.Id, "finish", default));
        Assert.Equal(RaceStatus.AwaitingResults, (await service.GetPreviewAsync(race.Id, null))!.Status);
        db.ChangeTracker.Clear();
        var manager = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<User>>();
        Assert.True((await manager.DeleteAsync((await manager.FindByIdAsync(owner.Id))!)).Succeeded);
        Assert.Equal(RaceStatus.Abandoned, (await service.GetPreviewAsync(second.Id, "rider"))!.Status);
        Assert.Equal(ServiceActionResult.Success, await service.ChangeRegistrationAsync(second.Id, "rider", "rider", "withdraw"));
        Assert.Equal(ServiceActionResult.Conflict, await service.RegisterAsync(second.Id, "rider"));
    }

    [Fact]
    public async Task PublicRaceHandlesApprovalWithdrawalAndCancellation()
    {
        using var app = new AccountApplication();
        using var owner = await SignedInRaceClientAsync(app);
        await CreateOtherSettingsUserAsync(app);
        using var rider = app.CreateAccountClient();
        using var guest = app.CreateAccountClient();
        var login = LoginFields();
        login["Login.Email"] = "other@example.com";
        await SubmitAsync(rider, login);
        var ownerToken = await ClubRequestTokenAsync(owner);
        var riderToken = await ClubRequestTokenAsync(rider);
        var fields = RaceFields();
        fields["StartDate"] = "2099-01-02T09:00";
        fields["EndDate"] = "2099-01-02T11:00";
        var path = (await SubmitRaceAsync(owner, fields)).Headers.Location!.OriginalString;
        var settings = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ownerToken, ["Capacity"] = "1", ["RequestApproval"] = "true",
            ["RegistrationEndsUtc"] = "2099-01-02T10:00"
        };
        var invalid = await owner.PostAsync(path + "/Publish", new FormUrlEncodedContent(settings));
        Assert.Contains("close by the start", await invalid.Content.ReadAsStringAsync());
        settings.Remove("RegistrationEndsUtc");
        Assert.Equal(HttpStatusCode.Redirect, (await owner.PostAsync(path + "/Publish", new FormUrlEncodedContent(settings))).StatusCode);
        Assert.Contains("Sign in to register", await guest.GetStringAsync(path));
        Assert.Contains("Apply to race", await rider.GetStringAsync(path));
        Assert.Equal(HttpStatusCode.NoContent, await ClubPostAsync(rider, path + "/Register", riderToken));
        Assert.Contains("Pending", await rider.GetStringAsync(path));
        var mine = await rider.GetStringAsync("/Races/Mine");
        Assert.Contains("Winter race", mine);
        Assert.Contains("Pending", mine);
        Assert.Equal(HttpStatusCode.Forbidden, await ClubPostAsync(rider, path + "/Registration", riderToken, "decision", "approve"));
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var id = (await db.RaceRegistrations.AsNoTracking().SingleAsync()).UserId;
        var response = await owner.PostAsync(path + "/Registration", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ownerToken, ["riderId"] = id, ["decision"] = "approve"
        }));
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Contains("Withdraw", await rider.GetStringAsync(path));
        Assert.Equal(HttpStatusCode.Conflict, await ClubPostAsync(owner, path + "/Register", ownerToken));
        Assert.Equal(HttpStatusCode.NoContent, await ClubPostAsync(rider, path + "/Registration", riderToken, "decision", "withdraw"));
        Assert.Equal(HttpStatusCode.NoContent, await ClubPostAsync(rider, path + "/Register", riderToken));
        Assert.Equal(RegistrationStatus.Pending, (await db.RaceRegistrations.AsNoTracking().SingleAsync()).Status);
        Assert.Equal(HttpStatusCode.NotFound, await ClubPostAsync(rider, path + "/Transition", riderToken, "decision", "cancel"));
        Assert.Equal(HttpStatusCode.NoContent, await ClubPostAsync(owner, path + "/Transition", ownerToken, "decision", "cancel"));
        Assert.Contains("Cancelled", await guest.GetStringAsync(path));
        Assert.Equal(HttpStatusCode.Conflict, await ClubPostAsync(owner, path + "/Register", ownerToken));
    }

    [Fact]
    public async Task ClockControlsVisibilityStartResultsAndConfirmation()
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var start = new DateTimeOffset(2035, 6, 1, 12, 0, 0, TimeSpan.Zero);
        var clock = new RaceClock(start.AddHours(-5));
        var service = new RaceService(db, clock);
        var owner = new User { Id = "owner" };
        var race = new Race { Name = "Trail", StartDate = start, EndDate = start.AddHours(1), Organizers = [owner] };
        db.AddRange(race, new User { Id = "one" }, new User { Id = "two" }, new User { Id = "three" });
        await db.SaveChangesAsync();
        int id = race.Id;
        Assert.Equal(ServiceActionResult.Success, await service.PublishAsync(id, owner.Id, start.UtcDateTime.AddHours(-4),
            start.UtcDateTime.AddHours(-3), null, false, 3, null));
        Assert.Null(await service.GetPreviewAsync(id, null));
        Assert.Equal(RaceStatus.Scheduled, Assert.Single(await service.MyRacesAsync(owner.Id, default)).Status);
        clock.Now = start.AddHours(-4);
        Assert.Equal(RaceStatus.Published, (await service.GetPreviewAsync(id, null))!.Status);
        Assert.Equal(ServiceActionResult.Conflict, await service.RegisterAsync(id, "one"));
        clock.Now = start.AddHours(-3);
        foreach (var user in new[] { "owner", "one", "two", "two" })
            Assert.Equal(ServiceActionResult.Success, await service.RegisterAsync(id, user));
        Assert.Equal(ServiceActionResult.Conflict, await service.RegisterAsync(id, "three"));
        Assert.Equal(ServiceActionResult.Success, await service.ChangeRegistrationAsync(id, "owner", "two", "remove"));
        Assert.Equal(ServiceActionResult.Conflict, await service.RegisterAsync(id, "two"));
        Assert.Equal(ServiceActionResult.Success, await service.RegisterAsync(id, "three"));

        clock.Now = start;
        Assert.Equal(RaceStatus.InProgress, (await service.GetPreviewAsync(id, null))!.Status);
        Assert.Equal(ServiceActionResult.Conflict, await service.ChangeRegistrationAsync(id, "one", "one", "withdraw"));
        clock.Now = start.AddHours(1);
        Assert.Equal(RaceStatus.AwaitingResults, (await service.GetPreviewAsync(id, null))!.Status);
        var first = new RaceResultRequest("one", TimeSpan.FromMinutes(40));
        var other = new RaceResultRequest("three", null, FinishStatus.DNF);
        var organizer = new RaceResultRequest("owner", TimeSpan.FromMinutes(30));
        Assert.Equal(ServiceActionResult.InvalidInput, await service.RecordResultsAsync(id, "owner", [first], default));
        Assert.Null(await service.GetStandingsAsync(id, null, default));
        Assert.Equal(ServiceActionResult.Success, await service.RecordResultsAsync(id, "owner", [organizer, first, other], default));
        var rows = await service.GetStandingsAsync(id, null, default);
        Assert.Equal(1, rows!.Single(r => r.UserId == "one").Placement);
        Assert.Null(rows!.Single(r => r.UserId == "owner").Placement);
        Assert.Equal(FinishStatus.DNF, rows!.Single(r => r.UserId == "three").Outcome);
        clock.Now = clock.Now.AddHours(47);
        Assert.Equal(ServiceActionResult.Conflict, await service.TransitionAsync(id, "owner", "confirm", default));
        var correction = new RaceResultRequest("three", TimeSpan.FromMinutes(35));
        Assert.Equal(ServiceActionResult.Success, await service.RecordResultsAsync(id, "owner", [first, correction, organizer], default));
        clock.Now = clock.Now.AddHours(1);
        Assert.Equal(ServiceActionResult.Conflict, await service.RecordResultsAsync(id, "owner", [first, other, organizer], default));
        Assert.Equal(ServiceActionResult.Success, await service.TransitionAsync(id, "owner", "confirm", default));
        Assert.Equal(RaceStatus.Completed, (await service.GetPreviewAsync(id, null))!.Status);
        Assert.False((await service.GetPreviewAsync(id, "owner"))!.CanEdit);
        Assert.Equal("three", (await service.GetStandingsAsync(id, null, default))!.First().UserId);
    }
}
