using System.Net;
using BicycleRacing.Database;
using BicycleRacing.Database.Entities;
using BicycleRacing.Database.Enums;
using BicycleRacing.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BicycleRacing.Tests;

public partial class EnterAccountTests
{
    [Fact]
    public async Task DeleteAccountCleansFriendshipsTransfersClubsAndOnlyDeletesSoleDrafts()
    {
        using var app = new AccountApplication();
        using var client = await SignedInSettingsClientAsync(app);
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var owner = await db.Users.SingleAsync();
            var early = new User { Id = "z" };
            var late = new User { Id = "a" };
            var now = DateTimeOffset.UtcNow;
            var club = new Club
            {
                Name = "Transfer",
                Memberships =
                [
                    new() { User = owner, Role = ClubRole.Owner, JoinedAt = now.AddDays(-3) },
                    new() { User = late, JoinedAt = now },
                    new() { User = early, JoinedAt = now.AddDays(-1) }
                ]
            };
            var empty = new Club
            {
                Name = "Empty",
                Memberships = [new() { User = owner, Role = ClubRole.Owner }]
            };
            db.AddRange(club, empty,
                new RaceBanner { Race = new Race { Name = "Private", Organizers = [owner] }, Data = [1] },
                new Race { Name = "Shared", Organizers = [owner, early], Club = empty },
                new Race { Name = "Published", Status = RaceStatus.Scheduled, Organizers = [owner], Club = empty },
                new Race { Name = "Unrelated", Organizers = [late], Club = club });
            await db.SaveChangesAsync();
            var friends = new FriendshipService(db);
            await friends.AddFriendAsync(owner.Id, early.Id);
            await friends.AddFriendAsync(early.Id, late.Id);
        }

        var response = await SubmitSettingsAsync(client, null, new() { ["Input.Password"] = "Ride123!" },
            SettingsUrl + "/DeletePersonalData");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        using var check = app.Services.CreateScope();
        var context = check.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = await context.Users.Include(user => user.Friends).ToListAsync();
        Assert.Equal(2, users.Count);
        Assert.All(users, user => Assert.Single(user.Friends));
        var remaining = await context.Clubs.Include(c => c.Memberships).SingleAsync();
        Assert.Equal("Transfer", remaining.Name);
        Assert.Equal("z", remaining.Memberships.Single(m => m.Role == ClubRole.Owner).UserId);
        Assert.Empty(await context.RaceBanners.ToListAsync());
        var races = await context.Races.Include(r => r.Organizers).ToDictionaryAsync(r => r.Name);
        Assert.Equal(3, races.Count);
        Assert.Null(races["Shared"].ClubId);
        Assert.Equal("z", Assert.Single(races["Shared"].Organizers).Id);
        Assert.Null(races["Published"].ClubId);
        Assert.True(races["Published"].ArchivedClubRace);
        Assert.Equal(RaceStatus.Abandoned, races["Published"].Status);
        Assert.Null(await new RaceService(context, TimeProvider.System).GetPreviewAsync(races["Published"].Id, null));
        Assert.Equal(remaining.Id, races["Unrelated"].ClubId);
    }

    [Fact]
    public async Task MultipleDeletedRidersKeepAnonymousResultsInSameRace()
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var race = new Race
        {
            Name = "Road", Status = RaceStatus.Completed,
            Club = new Club { Name = "Road", Memberships = [new() { User = new User { Id = "viewer" }, Role = ClubRole.Owner }] },
            Scores = [new() { User = new User { Id = "first" }, Placement = 1, Time = TimeSpan.FromMinutes(12) },
                      new() { User = new User { Id = "second" }, Placement = 2, Time = TimeSpan.FromMinutes(15) }]
        };
        db.Add(race);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        foreach (var id in new[] { "first", "second" })
            Assert.True((await manager.DeleteAsync((await manager.FindByIdAsync(id))!)).Succeeded);

        var rows = await new RaceService(db, TimeProvider.System).GetStandingsAsync(race.Id, "viewer", default);
        Assert.NotNull(rows);
        Assert.Equal(new[] { 1, 2 }, rows.Select(row => row.Placement!.Value));
        Assert.Equal(new[] { 12d, 15d }, rows.Select(row => row.Time!.Value.TotalMinutes));
        Assert.All(rows, row =>
        {
            Assert.Null(row.UserId);
            Assert.Null(row.Username);
            Assert.Equal("Deleted rider", row.DisplayName);
        });
    }

    [Fact]
    public async Task StaleAccountDeletionRollsBackDraftAndFriendshipCleanup()
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var owner = new User { Id = "owner" };
        db.AddRange(new User { Id = "friend" }, new Race { Name = "Draft", Organizers = [owner] });
        await db.SaveChangesAsync();
        await new FriendshipService(db).AddFriendAsync(owner.Id, "friend");
        db.ChangeTracker.Clear();
        owner.ConcurrencyStamp = "stale";
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        Assert.False((await manager.DeleteAsync(owner)).Succeeded);
        db.ChangeTracker.Clear();
        Assert.Equal(1, await db.Races.CountAsync());
        Assert.Equal(2, await db.Set<Dictionary<string, object>>("UserFriends").CountAsync());
    }

    [Fact]
    public async Task EmailIndexRejectsDuplicateNormalizedEmailsAndIdentityReportsConflict()
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.Users.Add(new User { NormalizedEmail = "RIDER@EXAMPLE.COM" });
        await db.SaveChangesAsync();
        var store = scope.ServiceProvider.GetRequiredService<IUserStore<User>>();
        var duplicate = new User { Email = "rider@example.com", NormalizedEmail = "RIDER@EXAMPLE.COM" };
        var result = await store.CreateAsync(duplicate, default);
        Assert.Equal("DuplicateEmail", Assert.Single(result.Errors).Code);
        Assert.Equal(1, await db.Users.CountAsync());
    }
}
