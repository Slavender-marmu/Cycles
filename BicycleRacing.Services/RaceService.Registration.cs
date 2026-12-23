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
        if (!await applicationDbContext.ClubMemberships.AnyAsync(m => m.ClubId == clubId && m.UserId == userId, cancellationToken))
            return null;
        var now = timeProvider.GetUtcNow();
        var rows = await RaceDetails(VisibleRaces(userId).Where(r => r.ClubId == clubId &&
            r.Status != RaceStatus.Draft && (r.PublishAtUtc == null || r.PublishAtUtc <= now.UtcDateTime)), userId)
            .ToListAsync(cancellationToken);
        return rows.Select(r => r.At(now)).OrderBy(r => r.StartDate).ThenBy(r => r.Id)
            .Select(r => new ClubRaceSummary(r.Id, r.Name, r.Status, r.StartDate, r.CanRegister,
                r.Registration == RegistrationStatus.Confirmed, r.Registration, r.RequestApproval)).ToList();
    }

    // Serialize decisions for the same race before reading the remaining seats.
    // SQLite takes a write lock at the start of the serializable transaction.
    private IQueryable<Race> LockedRace(int id) => applicationDbContext.Database.IsSqlServer()
        ? applicationDbContext.Races.FromSqlInterpolated($"SELECT * FROM [Races] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {id}")
        : applicationDbContext.Races.Where(r => r.Id == id);

    public Task<ClubActionResult> RegisterAsync(int raceId, string userId, CancellationToken cancellationToken = default) =>
        ChangeRegistrationAsync(raceId, userId, userId, "register", cancellationToken);

    public async Task<ClubActionResult> ChangeRegistrationAsync(int raceId, string actorId, string riderId,
        string action, CancellationToken token = default)
    {
        await using var tx = await applicationDbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        if (await LockedRace(raceId).SingleOrDefaultAsync(token) == null) return ClubActionResult.NotFound;
        var race = await GetPreviewAsync(raceId, actorId, token);
        if (race is null || race.Status is RaceStatus.Draft or RaceStatus.Scheduled) return ClubActionResult.NotFound;
        var self = action is "register" or "withdraw";
        if (self ? actorId != riderId : !race.IsOrganizer) return ClubActionResult.Forbidden;

        var entry = await applicationDbContext.RaceRegistrations.SingleOrDefaultAsync(e =>
            e.RaceId == raceId && e.UserId == riderId, token);
        if (action == "register")
        {
            if (entry?.Status is RegistrationStatus.Confirmed or RegistrationStatus.Pending)
                return ClubActionResult.Success;
            if (!race.CanRegister) return ClubActionResult.Conflict;
            if (entry == null)
            {
                entry = new RaceRegistration { RaceId = raceId, UserId = riderId };
                applicationDbContext.RaceRegistrations.Add(entry);
            }
            entry.RegisteredAtUtc = race.Now.UtcDateTime;
            entry.Status = race.RequestApproval ? RegistrationStatus.Pending : RegistrationStatus.Confirmed;
        }
        else
        {
            if (entry == null) return ClubActionResult.NotFound;
            var next = action switch
            {
                "withdraw" when race.CanWithdraw => RegistrationStatus.Withdrawn,
                "approve" when race.BeforeStart && !race.Full && entry.Status == RegistrationStatus.Pending => RegistrationStatus.Confirmed,
                "reject" when race.BeforeStart && entry.Status == RegistrationStatus.Pending => RegistrationStatus.Rejected,
                "remove" when race.BeforeStart && entry.Status == RegistrationStatus.Confirmed => RegistrationStatus.Removed,
                _ => (RegistrationStatus?)null
            };
            if (next == null) return ClubActionResult.Conflict;
            entry.Status = next.Value;
        }

        await applicationDbContext.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        return ClubActionResult.Success;
    }

    public async Task<ClubActionResult> TransitionAsync(int raceId, string actorId, string action, CancellationToken token)
    {
        await using var tx = await applicationDbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        var race = await LockedRace(raceId).SingleOrDefaultAsync(token);
        var details = await GetPreviewAsync(raceId, actorId, token);
        if (race is null || details is not { IsOrganizer: true }) return ClubActionResult.NotFound;
        switch (action)
        {
            case "delete" when details.Status == RaceStatus.Draft:
                applicationDbContext.Races.Remove(race);
                break;
            case "cancel" when details.BeforeStart:
                race.Status = RaceStatus.Cancelled;
                break;
            case "finish" when details.Status == RaceStatus.InProgress:
                race.Status = RaceStatus.AwaitingResults;
                break;
            case "confirm" when details.CanConfirm:
                race.Status = RaceStatus.Completed;
                break;
            default:
                return ClubActionResult.Conflict;
        }
        await applicationDbContext.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        return ClubActionResult.Success;
    }

    public async Task<List<ClubRaceRider>?> GetEntrantsAsync(int raceId, string userId, CancellationToken token)
    {
        var race = await GetPreviewAsync(raceId, userId, token);
        if (race is not { IsOrganizer: true } || race.Status == RaceStatus.Draft) return null;
        return await applicationDbContext.RaceRegistrations.Where(e => e.RaceId == raceId &&
                (e.Status == RegistrationStatus.Confirmed || e.Status == RegistrationStatus.Pending))
            .OrderBy(e => e.RegisteredAtUtc).ThenBy(e => e.User.UserName)
            .Select(e => new ClubRaceRider(e.UserId, e.User.DisplayName, e.User.UserName, e.Status,
                e.Race.Organizers.Any(o => o.Id == e.UserId))).ToListAsync(token);
    }
}
