using System.Data;
using BicycleRacing.Database.Entities;
using BicycleRacing.Database.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace BicycleRacing.Database;

public sealed class ApplicationUserStore(ApplicationDbContext applicationDbContext, IdentityErrorDescriber identityErrorDescriber)
    : UserStore<User, IdentityRole, ApplicationDbContext>(applicationDbContext, identityErrorDescriber)
{
    public override Task<IdentityResult> CreateAsync(User user, CancellationToken cancellationToken = default) =>
        SaveWithEmailCheckAsync(user, () => base.CreateAsync(user, cancellationToken), cancellationToken);

    public override Task<IdentityResult> UpdateAsync(User user, CancellationToken cancellationToken = default) =>
        SaveWithEmailCheckAsync(user, () => base.UpdateAsync(user, cancellationToken), cancellationToken);

    private async Task<IdentityResult> SaveWithEmailCheckAsync(User user, Func<Task<IdentityResult>> save,
        CancellationToken cancellationToken)
    {
        try
        {
            return await save();
        }
        catch (DbUpdateException) when (user.NormalizedEmail is not null)
        {
            // A concurrent save may have claimed this email after Identity validated it.
            if (!await Context.Users.AnyAsync(other => other.Id != user.Id &&
                    other.NormalizedEmail == user.NormalizedEmail, cancellationToken))
                throw;

            Context.Entry(user).State = EntityState.Detached;
            return IdentityResult.Failed(ErrorDescriber.DuplicateEmail(user.Email!));
        }
    }

    public override async Task<IdentityResult> DeleteAsync(User user, CancellationToken cancellationToken = default)
    {
        await using var transaction = await Context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var ownedClubs = await Context.ClubMemberships
            .Where(member => member.UserId == user.Id && member.Role == ClubRole.Owner)
            .Select(member => member.ClubId).ToListAsync(cancellationToken);

        // Attach only the account. A detached navigation graph can contain stale links.
        var entry = Context.Entry(user);
        if (entry.State == EntityState.Detached)
            entry.State = EntityState.Unchanged;

        var links = Context.Set<Dictionary<string, object>>("UserFriends");
        links.RemoveRange(await links
            .Where(link => EF.Property<string>(link, "FriendId") == user.Id ||
                           EF.Property<string>(link, "UserId") == user.Id)
            .ToListAsync(cancellationToken));

        Context.Races.RemoveRange(await Context.Races.Where(race => race.Status == RaceStatus.Draft &&
                race.Organizers.Any(organizer => organizer.Id == user.Id) &&
                !race.Organizers.Any(organizer => organizer.Id != user.Id))
            .ToListAsync(cancellationToken));

        await Context.Races.Where(race => race.Status != RaceStatus.Draft &&
                race.Status != RaceStatus.Completed && race.Status != RaceStatus.Cancelled &&
                race.Organizers.Any(organizer => organizer.Id == user.Id) &&
                !race.Organizers.Any(organizer => organizer.Id != user.Id))
            .ExecuteUpdateAsync(setters => setters.SetProperty(race => race.Status, RaceStatus.Abandoned), cancellationToken);

        // Release the unique owner slot before promoting a successor.
        var result = await base.DeleteAsync(user, cancellationToken);
        if (!result.Succeeded)
            return result;

        foreach (var clubId in ownedClubs)
        {
            // SQLite cannot order DateTimeOffset values. Compare actual instants in memory.
            var members = await Context.ClubMemberships.Where(member => member.ClubId == clubId)
                .Select(member => new { member.UserId, member.JoinedAt }).ToListAsync(cancellationToken);
            var successor = members.OrderBy(member => member.JoinedAt)
                .ThenBy(member => member.UserId, StringComparer.Ordinal).FirstOrDefault();
            if (successor is null)
            {
                await Context.Races.Where(race => race.ClubId == clubId)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(race => race.ClubId, (int?)null)
                        .SetProperty(race => race.ArchivedClubRace, true), cancellationToken);
                await Context.Clubs.Where(club => club.Id == clubId).ExecuteDeleteAsync(cancellationToken);
                continue;
            }

            await Context.ClubMemberships.Where(member => member.ClubId == clubId && member.UserId == successor.UserId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(member => member.Role, ClubRole.Owner), cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return result;
    }
}
