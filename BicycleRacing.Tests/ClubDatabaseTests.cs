using BicycleRacing.Database;
using BicycleRacing.Database.Entities;
using BicycleRacing.Database.Enums;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BicycleRacing.Tests;

public class ClubDatabaseTests : IAsyncLifetime
{
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private ApplicationDbContext database = null!;

    public async Task InitializeAsync()
    {
        await connection.OpenAsync();
        database = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection).Options);
        await database.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        await database.DisposeAsync();
        await connection.DisposeAsync();
    }

    [Theory]
    [InlineData("owner", ClubRole.Member)]
    [InlineData("rider", ClubRole.Owner)]
    [InlineData("rider", (ClubRole)2)]
    public async Task MembershipConstraintsRejectDuplicatesSecondOwnersAndUnknownRoles(string userId, ClubRole role)
    {
        var club = new Club
        {
            Name = "Road riders",
            Memberships = [new ClubMembership { User = new User { Id = "owner" }, Role = ClubRole.Owner }]
        };
        database.AddRange(club, new User { Id = "rider" });
        await database.SaveChangesAsync();
        database.ChangeTracker.Clear();

        database.ClubMemberships.Add(new ClubMembership { ClubId = club.Id, UserId = userId, Role = role });
        await Assert.ThrowsAsync<DbUpdateException>(() => database.SaveChangesAsync());
    }

    [Fact]
    public async Task DeletingAccountRemovesMembershipAndPreservesChatWithoutAuthor()
    {
        var rider = new User { Id = "rider" };
        var club = new Club
        {
            Name = "Road riders",
            Memberships =
            [
                new ClubMembership { User = new User { Id = "owner" }, Role = ClubRole.Owner },
                new ClubMembership { User = rider }
            ]
        };
        database.ClubMessages.Add(new ClubMessage { Club = club, Author = rider, Text = "See you on Sunday." });
        await database.SaveChangesAsync();
        database.ChangeTracker.Clear();

        database.Users.Remove(await database.Users.SingleAsync(user => user.Id == rider.Id));
        await database.SaveChangesAsync();
        database.ChangeTracker.Clear();

        Assert.Equal("owner", (await database.ClubMemberships.SingleAsync()).UserId);
        var savedMessage = await database.ClubMessages.SingleAsync();
        Assert.Equal(club.Id, savedMessage.ClubId);
        Assert.Null(savedMessage.AuthorId);
        Assert.Equal("See you on Sunday.", savedMessage.Text);
    }

    [Fact]
    public async Task ClubDeletionRequiresHandlingLinkedRacesAndCascadesMembershipsAndChat()
    {
        var rider = new User { Id = "rider" };
        var club = new Club
        {
            Name = "Road riders",
            Memberships = [new ClubMembership { User = rider }],
            Races = [new Race { Name = "Club race" }]
        };
        database.ClubMessages.Add(new ClubMessage { Club = club, Author = rider, Text = "Race day!" });
        var independentRace = new Race { Name = "Independent race" };
        database.Races.Add(independentRace);
        await database.SaveChangesAsync();
        database.ChangeTracker.Clear();

        var savedClub = await database.Clubs.Include(saved => saved.Races).SingleAsync();
        database.Clubs.Remove(savedClub);
        await Assert.ThrowsAsync<DbUpdateException>(() => database.SaveChangesAsync());
        database.ChangeTracker.Clear();

        database.Races.Remove(await database.Races.SingleAsync(race => race.ClubId == savedClub.Id));
        await database.SaveChangesAsync();
        database.Clubs.Remove(await database.Clubs.SingleAsync());
        await database.SaveChangesAsync();

        Assert.Empty(await database.ClubMemberships.ToListAsync());
        Assert.Empty(await database.ClubMessages.ToListAsync());
        var savedRace = await database.Races.SingleAsync();
        Assert.Equal(independentRace.Id, savedRace.Id);
        Assert.Null(savedRace.ClubId);
        Assert.Equal(rider.Id, (await database.Users.SingleAsync()).Id);
    }
}
