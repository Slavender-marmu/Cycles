using BicycleRacing.Database;
using BicycleRacing.Database.Entities;
using BicycleRacing.Database.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BicycleRacing.Api.Development;

internal static class ClubDevelopmentSeed
{
    private const string OrganizerId = "03127424-8b12-4369-b03c-064c8ccd748a";
    private const string RiderId = "a9152c49-8e04-4685-93ee-1e99955d1f58";
    private const string Password = "ClubDemo!2026";
    private const string RoadClubName = "Demo Road Club";
    private const string GravelClubName = "Demo Gravel Club";
    private const string DraftName = "Demo Road Draft";

    public static async Task SeedAsync(IServiceProvider serviceProvider)
    {
        await using var scope = serviceProvider.CreateAsyncScope();
        var applicationDbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        await applicationDbContext.Database.MigrateAsync();
        await using var transaction = await applicationDbContext.Database.BeginTransactionAsync();

        var organizer = await GetOrCreateUserAsync(userManager, OrganizerId, "demo_club_organizer",
            "club-organizer@example.test", "Demo Organizer");
        var rider = await GetOrCreateUserAsync(userManager, RiderId, "demo_club_rider",
            "club-rider@example.test", "Demo Rider");

        if (!await applicationDbContext.Clubs.AnyAsync(club => club.Name == RoadClubName))
        {
            var roadClub = new Club
            {
                Name = RoadClubName,
                Description = "A sample club with races and chat.",
                Memberships =
                [
                    new ClubMembership { User = organizer, Role = ClubRole.Owner },
                    new ClubMembership { User = rider }
                ]
            };

            var open = CreateRace("Demo Road Open", RaceStatus.RegistrationOpen, now.AddDays(14), organizer);
            var pending = CreateRace("Demo Road Awaiting Results", RaceStatus.RegistrationClosed, now.AddDays(-1), organizer);
            pending.Registrations.Add(new RaceRegistration { User = rider });
            var complete = CreateRace("Demo Road Results", RaceStatus.Completed, now.AddDays(-3), organizer);
            complete.Registrations = [new() { User = organizer }, new() { User = rider }];
            complete.Scores =
            [
                new Score { User = rider, Placement = 1, Time = TimeSpan.FromMinutes(42) },
                new Score { User = organizer, Time = TimeSpan.FromMinutes(45) }
            ];
            roadClub.Races = [open, pending, complete];

            applicationDbContext.ClubMessages.AddRange(
                new ClubMessage { Club = roadClub, Author = organizer, Text = "Welcome to the Demo Road Club!", SentAt = now.AddMinutes(-10) },
                new ClubMessage { Club = roadClub, Author = rider, Text = "See you at the next race.", SentAt = now.AddMinutes(-5) });
        }

        if (!await applicationDbContext.Clubs.AnyAsync(club => club.Name == GravelClubName))
        {
            applicationDbContext.Clubs.Add(new Club
            {
                Name = GravelClubName,
                Description = "Join this club to try the membership controls.",
                Memberships = [new ClubMembership { User = rider, Role = ClubRole.Owner }]
            });
        }

        if (!await applicationDbContext.Races.AnyAsync(race => race.Name == DraftName &&
                race.Organizers.Any(user => user.Id == OrganizerId)))
            applicationDbContext.Races.Add(CreateRace(DraftName, RaceStatus.Draft, now.AddDays(21), organizer));

        RaceDevelopmentSeed.AddExamples(applicationDbContext, organizer, rider, now);
        await applicationDbContext.SaveChangesAsync();
        await transaction.CommitAsync();
        Console.WriteLine("Club and race examples are ready.");
    }

    private static async Task<User> GetOrCreateUserAsync(UserManager<User> userManager, string id, string username, string email,
        string displayName)
    {
        var existing = await userManager.FindByIdAsync(id);
        if (existing is not null)
            return existing;

        var user = new User { Id = id, UserName = username, Email = email, EmailConfirmed = true, DisplayName = displayName };
        var result = await userManager.CreateAsync(user, Password);
        if (!result.Succeeded)
            throw new InvalidOperationException($"Could not create {email}: {string.Join(", ", result.Errors.Select(error => error.Description))}");

        return user;
    }

    private static Race CreateRace(string name, RaceStatus status, DateTimeOffset start, User organizer) => new()
    {
        Name = name,
        Category = RaceCategory.Road,
        Status = status,
        StartDate = start,
        EndDate = start.AddHours(2),
        Organizers = [organizer]
    };
}
