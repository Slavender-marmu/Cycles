using BicycleRacing.Database;
using BicycleRacing.Database.Entities;
using BicycleRacing.Database.Enums;
using BicycleRacing.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BicycleRacing.Services;

public class ClubService(ApplicationDbContext applicationDbContext)
{
    public Task<List<ClubSummary>> GetOwnedAsync(string userId, CancellationToken token) =>
        Summaries(applicationDbContext.Clubs.Where(c => c.Memberships.Any(m => m.UserId == userId &&
            m.Role == ClubRole.Owner)), userId).ToListAsync(token);

    public Task<List<ClubSummary>> GetDirectoryAsync(string userId, CancellationToken cancellationToken = default) =>
        Summaries(applicationDbContext.Clubs.OrderBy(club => club.Name).ThenBy(club => club.Id), userId)
            .ToListAsync(cancellationToken);

    public Task<ClubSummary?> GetClubAsync(int clubId, string userId, CancellationToken cancellationToken = default) =>
        Summaries(applicationDbContext.Clubs.Where(club => club.Id == clubId), userId).SingleOrDefaultAsync(cancellationToken);

    public Task<List<ClubMember>?> GetMembersAsync(int clubId, string userId, CancellationToken cancellationToken = default) =>
        applicationDbContext.Clubs
            .Where(club => club.Id == clubId && club.Memberships.Any(member => member.UserId == userId))
            .Select(club => club.Memberships
                .OrderByDescending(member => member.Role).ThenBy(member => member.User.UserName).ThenBy(member => member.UserId)
                .Select(member => new ClubMember(member.UserId, member.User.DisplayName, member.User.UserName, member.Role))
                .ToList())
            .SingleOrDefaultAsync(cancellationToken);

    public Task<ClubRole?> GetRoleAsync(int clubId, string userId, CancellationToken cancellationToken = default) =>
        Memberships(clubId).Where(member => member.UserId == userId).Select(member => (ClubRole?)member.Role)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<ClubActionResult> JoinAsync(int clubId, string userId, CancellationToken cancellationToken = default)
    {
        if (await GetRoleAsync(clubId, userId, cancellationToken) is not null)
            return ClubActionResult.Success;

        if (!await CanJoinAsync(clubId, userId, cancellationToken))
            return ClubActionResult.NotFound;

        var membership = new ClubMembership { ClubId = clubId, UserId = userId };
        applicationDbContext.ClubMemberships.Add(membership);

        try
        {
            await applicationDbContext.SaveChangesAsync(cancellationToken);
            return ClubActionResult.Success;
        }
        catch (DbUpdateException)
        {
            applicationDbContext.Entry(membership).State = EntityState.Detached;
            if (await GetRoleAsync(clubId, userId, cancellationToken) is not null)
                return ClubActionResult.Success;

            if (!await CanJoinAsync(clubId, userId, cancellationToken))
                return ClubActionResult.NotFound;

            throw;
        }
    }

    public async Task<ClubActionResult> LeaveAsync(int clubId, string userId, CancellationToken cancellationToken = default)
    {
        var deleted = await Memberships(clubId)
            .Where(member => member.UserId == userId && member.Role == ClubRole.Member)
            .ExecuteDeleteAsync(cancellationToken);
        if (deleted > 0)
        {
            var tracked = applicationDbContext.ClubMemberships.Local
                .FirstOrDefault(member => member.ClubId == clubId && member.UserId == userId);
            if (tracked is not null)
                applicationDbContext.Entry(tracked).State = EntityState.Detached;

            return ClubActionResult.Success;
        }

        if (await GetRoleAsync(clubId, userId, cancellationToken) == ClubRole.Owner)
            return ClubActionResult.Conflict;

        return await applicationDbContext.Clubs.AnyAsync(club => club.Id == clubId, cancellationToken)
            ? ClubActionResult.Success
            : ClubActionResult.NotFound;
    }

    private IQueryable<ClubMembership> Memberships(int clubId) =>
        applicationDbContext.ClubMemberships.Where(member => member.ClubId == clubId);

    private static IQueryable<ClubSummary> Summaries(IQueryable<Club> clubs, string userId) =>
        clubs.Select(club => new ClubSummary(club.Id, club.Name, club.Description, club.Memberships.Count,
            club.Memberships.Where(member => member.UserId == userId).Select(member => (ClubRole?)member.Role).FirstOrDefault()));

    private Task<bool> CanJoinAsync(int clubId, string userId, CancellationToken cancellationToken) =>
        applicationDbContext.Clubs.AnyAsync(club => club.Id == clubId &&
            applicationDbContext.Users.Any(user => user.Id == userId), cancellationToken);
}
