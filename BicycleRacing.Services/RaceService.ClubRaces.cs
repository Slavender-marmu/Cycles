using System.Data;
using BicycleRacing.Database.Entities;
using BicycleRacing.Database.Enums;
using BicycleRacing.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BicycleRacing.Services;

public partial class RaceService
{
    public async Task<List<ClubRaceSummary>?> GetClubRacesAsync(int clubId, string userId,
        CancellationToken cancellationToken = default)
    {
        var races = await database.Clubs
            .Where(club => club.Id == clubId && club.Memberships.Any(member => member.UserId == userId))
            .Select(club => club.Races.Where(race => race.Status != RaceStatus.Draft)
                .Select(race => new
                {
                    race.Id,
                    race.Name,
                    race.Status,
                    race.StartDate,
                    IsRegistered = race.Participants.Any(rider => rider.Id == userId)
                }).ToList())
            .SingleOrDefaultAsync(cancellationToken);

        var now = timeProvider.GetUtcNow();
        return races?.OrderBy(race => race.StartDate).ThenBy(race => race.Id)
            .Select(race =>
            {
                var status = ClubRaceStatusAt(race.Status, race.StartDate, now);
                return new ClubRaceSummary(race.Id, race.Name, status, race.StartDate,
                    status == RaceStatus.RegistrationOpen && !race.IsRegistered, race.IsRegistered);
            })
            .ToList();
    }

    public async Task<ClubActionResult> PublishForClubAsync(int raceId, int clubId, string userId,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var race = await database.Races.SingleOrDefaultAsync(candidate => candidate.Id == raceId
            && candidate.Organizers.Any(organizer => organizer.Id == userId), cancellationToken);
        if (race is null)
            return ClubActionResult.NotFound;

        var ownsClub = await database.ClubMemberships.AnyAsync(member =>
            member.ClubId == clubId && member.UserId == userId && member.Role == ClubRole.Owner, cancellationToken);
        if (!ownsClub)
            return ClubActionResult.Forbidden;

        if (race.ClubId == clubId && race.Status == RaceStatus.RegistrationOpen)
            return ClubActionResult.Success;

        if (race.Status != RaceStatus.Draft || (race.ClubId is not null && race.ClubId != clubId)
            || race.StartDate <= timeProvider.GetUtcNow())
            return ClubActionResult.Conflict;

        race.ClubId = clubId;
        race.Status = RaceStatus.RegistrationOpen;
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ClubActionResult.Success;
    }

    public async Task<ClubActionResult> RegisterAsync(int raceId, string userId,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var utcNow = now.UtcDateTime;
        var race = await VisibleRaces(userId).SingleOrDefaultAsync(candidate => candidate.Id == raceId
            && candidate.Status != RaceStatus.Draft && (candidate.PublishAtUtc == null || candidate.PublishAtUtc <= utcNow), cancellationToken);
        if (race is null)
            return ClubActionResult.NotFound;

        if (await database.Entry(race).Collection(candidate => candidate.Participants).Query()
            .AnyAsync(rider => rider.Id == userId, cancellationToken))
            return ClubActionResult.Success;

        if (race.RegistrationStartsUtc > utcNow || race.RegistrationEndsUtc <= utcNow
            || (race.ClubId is null
                ? race.Status is not (RaceStatus.Scheduled or RaceStatus.RegistrationOpen)
                : ClubRaceStatusAt(race.Status, race.StartDate, now) != RaceStatus.RegistrationOpen))
            return ClubActionResult.Conflict;

        var rider = await database.Users.SingleAsync(user => user.Id == userId, cancellationToken);
        race.Participants.Add(rider);
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ClubActionResult.Success;
    }

    public Task<List<ClubRaceRider>?> GetClubRaceEntrantsAsync(int raceId, string userId,
        CancellationToken cancellationToken = default) =>
        PublishedClubRaces(userId)
            .Where(race => race.Id == raceId && race.Organizers.Any(organizer => organizer.Id == userId))
            .Select(race => race.Participants.OrderBy(rider => rider.UserName).ThenBy(rider => rider.Id)
                .Select(rider => new ClubRaceRider(rider.Id, rider.DisplayName, rider.UserName)).ToList())
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<ClubActionResult> RecordClubRaceResultsAsync(int raceId, string userId,
        IReadOnlyList<ClubRaceResultInput> results, CancellationToken cancellationToken = default)
    {
        if (results.Count == 0 || results.Any(result => result is null || string.IsNullOrWhiteSpace(result.UserId)
                || result.Placement < 1 || result.Time is null || result.Time < TimeSpan.Zero)
            || results.Select(result => result.UserId).Distinct(StringComparer.Ordinal).Count() != results.Count)
            return ClubActionResult.InvalidInput;

        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var race = await PublishedClubRaces(userId).SingleOrDefaultAsync(candidate => candidate.Id == raceId
            && candidate.Organizers.Any(organizer => organizer.Id == userId), cancellationToken);
        if (race is null)
            return ClubActionResult.NotFound;

        if (race.Status is not (RaceStatus.RegistrationOpen or RaceStatus.RegistrationClosed or RaceStatus.InProgress)
            || race.StartDate > timeProvider.GetUtcNow())
            return ClubActionResult.Conflict;

        var riderIds = await database.Entry(race).Collection(candidate => candidate.Participants).Query()
            .Select(rider => rider.Id).ToListAsync(cancellationToken);
        var registered = riderIds.ToHashSet(StringComparer.Ordinal);
        if (results.Any(result => !registered.Contains(result.UserId)))
            return ClubActionResult.InvalidInput;

        database.Scores.AddRange(results.Select(result => new Score
        {
            RaceId = raceId, UserId = result.UserId, Placement = result.Placement, Time = result.Time!.Value
        }));
        race.Status = RaceStatus.Completed;
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ClubActionResult.Success;
    }

    public async Task<List<ClubRaceStanding>?> GetClubRaceStandingsAsync(int raceId, string userId,
        CancellationToken cancellationToken = default)
    {
        var standings = await PublishedClubRaces(userId)
            .Where(race => race.Id == raceId && race.Status == RaceStatus.Completed)
            .Select(race => race.Scores.Select(score => new ClubRaceStanding(score.UserId,
                    score.User == null ? "deleted user" : score.User.DisplayName, score.User == null ? null : score.User.UserName,
                    score.Placement, score.Time)).ToList())
            .SingleOrDefaultAsync(cancellationToken);

        return standings?.OrderBy(score => score.Placement).ThenBy(score => score.Time)
            .ThenBy(score => score.UserId, StringComparer.Ordinal).ToList();
    }

    private IQueryable<Race> PublishedClubRaces(string userId) =>
        database.Races.Where(race => race.ClubId != null && race.Status != RaceStatus.Draft
            && race.Club!.Memberships.Any(member => member.UserId == userId));

    private static RaceStatus ClubRaceStatusAt(RaceStatus status, DateTimeOffset start, DateTimeOffset now) =>
        status == RaceStatus.RegistrationOpen && start <= now ? RaceStatus.RegistrationClosed : status;
}
