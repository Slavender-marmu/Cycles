using System.Data;
using BicycleRacing.Database.Entities;
using BicycleRacing.Database.Enums;
using BicycleRacing.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BicycleRacing.Services;

public partial class RaceService
{
    public async Task<ClubActionResult> RecordResultsAsync(int raceId, string userId,
        IReadOnlyList<ClubRaceResultInput> results, CancellationToken token)
    {
        if (results.Count == 0 || results.Any(r => r is null || string.IsNullOrWhiteSpace(r.UserId)
            || !Enum.IsDefined(r.Outcome) || (r.Outcome == FinishStatus.Finished
                ? r.Time is null || r.Time <= TimeSpan.Zero : r.Time is not null)))
            return ClubActionResult.InvalidInput;

        await using var tx = await applicationDbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        var race = await LockedRace(raceId).SingleOrDefaultAsync(token);
        var details = await GetPreviewAsync(raceId, userId, token);
        if (race is null || details is not { IsOrganizer: true }) return ClubActionResult.NotFound;
        if (!details.CanRecord) return ClubActionResult.Conflict;

        var registered = await applicationDbContext.RaceRegistrations.Where(e => e.RaceId == raceId &&
            e.Status == RegistrationStatus.Confirmed).Select(e => e.UserId).ToListAsync(token);
        if (registered.Count != results.Count || !registered.ToHashSet().SetEquals(results.Select(r => r.UserId)))
            return ClubActionResult.InvalidInput;

        var organizers = await applicationDbContext.Entry(race).Collection(r => r.Organizers).Query()
            .Select(u => u.Id).ToListAsync(token);
        var existing = await applicationDbContext.Scores.Where(s => s.RaceId == raceId).ToListAsync(token);
        var scores = existing.Where(s => s.UserId != null).ToDictionary(s => s.UserId!);
        foreach (var result in results)
        {
            if (!scores.TryGetValue(result.UserId, out var score))
            {
                score = new Score { RaceId = raceId, UserId = result.UserId };
                applicationDbContext.Scores.Add(score);
                existing.Add(score);
            }
            score.Time = result.Time;
            score.Outcome = result.Outcome;
            score.Placement = null;
        }

        // Preserve anonymous finishers during corrections. Organizers ride unranked.
        int position = 1;
        foreach (var group in existing.Where(s => s.Outcome == FinishStatus.Finished &&
                     (s.UserId == null ? s.Placement != null : !organizers.Contains(s.UserId)))
                 .GroupBy(s => s.Time).OrderBy(g => g.Key))
        {
            foreach (var score in group) score.Placement = position;
            position += group.Count();
        }
        race.PreliminaryAtUtc ??= details.Now.UtcDateTime;
        race.Status = RaceStatus.Preliminary;
        await applicationDbContext.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        return ClubActionResult.Success;
    }

    public async Task<List<ClubRaceStanding>?> GetStandingsAsync(int raceId, string? userId, CancellationToken token)
    {
        if (await GetPreviewAsync(raceId, userId, token) is not { HasResults: true }) return null;
        return await VisibleRaces(userId).Where(r => r.Id == raceId).SelectMany(r => r.Scores)
            .OrderBy(s => s.Placement == null).ThenBy(s => s.Placement).ThenBy(s => s.Id)
            .Select(s => new ClubRaceStanding(s.UserId, s.User == null ? "Deleted rider" : s.User.DisplayName,
                s.User == null ? null : s.User.UserName, s.Placement, s.Time, s.Outcome)).ToListAsync(token);
    }
}
