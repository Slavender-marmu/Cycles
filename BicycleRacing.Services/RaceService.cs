using System.Data;
using BicycleRacing.Database;
using BicycleRacing.Database.Entities;
using BicycleRacing.Database.Enums;
using BicycleRacing.Services.Models.Dtos;
using BicycleRacing.Services.Models.Enums;
using BicycleRacing.Services.Models.Requests;
using BicycleRacing.Services.Models.Results;
using Microsoft.EntityFrameworkCore;

namespace BicycleRacing.Services;

public class RaceService(ApplicationDbContext applicationDbContext, TimeProvider timeProvider)
{
    public async Task<int?> CreateDraftAsync(string organizerId, SaveRaceRequest request,
        CancellationToken cancellationToken = default)
    {
        var organizer = await applicationDbContext.Users.SingleOrDefaultAsync(user => user.Id == organizerId, cancellationToken);
        if (organizer is null) return null;

        var race = new Race
        {
            Status = RaceStatus.Draft,
            Organizers = [organizer]
        };

        ApplyDetails(race, request);
        applicationDbContext.Races.Add(race);
        if (request.Banner is not null)
            AddBanner(race, request.Banner);

        await applicationDbContext.SaveChangesAsync(cancellationToken);
        return race.Id;
    }

    public async Task<RaceDetailsDto?> UpdateAsync(int id, string organizerId, SaveRaceRequest request,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await applicationDbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var race = await LockedRace(id).SingleOrDefaultAsync(cancellationToken);
        if (race is null)
            return null;

        if (!await CanUpdateAsync(id, organizerId, request, cancellationToken)) return null;
        ApplyDetails(race, request);
        if (request.Banner is not null)
        {
            var banner = await applicationDbContext.RaceBanners.FindAsync([id], cancellationToken);
            if (banner is null)
                AddBanner(race, request.Banner);
            else
            {
                banner.Data = request.Banner.Data;
                banner.ContentType = request.Banner.ContentType;
            }
        }

        await applicationDbContext.SaveChangesAsync(cancellationToken);
        var saved = await GetPreviewAsync(id, organizerId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return saved;
    }

    private async Task<bool> CanUpdateAsync(int id, string organizerId, SaveRaceRequest request, CancellationToken token)
    {
        var current = await GetPreviewAsync(id, organizerId, token);
        return current is { CanEdit: true } && (current.Status == RaceStatus.Draft ||
            request.StartDate > current.Now && RaceSchedule.ValidWindow(request.StartDate.UtcDateTime,
                current.Schedule.PublishAtUtc, current.Schedule.OpensUtc, current.Schedule.ClosesUtc));
    }

    public async Task<ServiceActionResult> PublishAsync(int id, string organizerId, DateTime? publishAtUtc,
        DateTime? registrationStartsUtc, DateTime? registrationEndsUtc, bool requestApproval, int? capacity,
        int? clubId, CancellationToken cancellationToken = default)
    {
        await using var transaction = await applicationDbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var race = await LockedRace(id).SingleOrDefaultAsync(r => !r.ArchivedClubRace
            && r.Organizers.Any(o => o.Id == organizerId), cancellationToken);
        if (race is null) return ServiceActionResult.NotFound;
        if (clubId.HasValue && !await applicationDbContext.ClubMemberships.AnyAsync(m => m.ClubId == clubId &&
                m.UserId == organizerId && m.Role == ClubRole.Owner, cancellationToken))
            return ServiceActionResult.Forbidden;
        if (race.ClubId != null && race.ClubId != clubId) return ServiceActionResult.Conflict;
        if (race.Status != RaceStatus.Draft)
            return race.ClubId == clubId && race.Status == RaceStatus.Published
                ? ServiceActionResult.Success : ServiceActionResult.Conflict;

        var now = timeProvider.GetUtcNow();
        if (capacity <= 0 || race.StartDate <= now || publishAtUtc <= now.UtcDateTime ||
            !RaceSchedule.ValidWindow(race.StartDate.UtcDateTime, publishAtUtc, registrationStartsUtc, registrationEndsUtc))
            return ServiceActionResult.InvalidInput;

        race.ClubId = clubId;
        race.Status = RaceStatus.Published;
        race.PublishAtUtc = publishAtUtc;
        race.RegistrationStartsUtc = registrationStartsUtc;
        race.RegistrationEndsUtc = registrationEndsUtc;
        race.RequestApproval = requestApproval;
        race.Capacity = capacity;
        await applicationDbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ServiceActionResult.Success;
    }

    public Task<List<RaceDiscoveryItemDto>> DiscoverAsync(string? viewerId, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        return ListAsync(VisibleRaces(viewerId).Where(race => race.Status != RaceStatus.Draft &&
            (race.PublishAtUtc == null || race.PublishAtUtc <= now)), viewerId, cancellationToken);
    }

    public Task<List<RaceDiscoveryItemDto>> MyRacesAsync(string userId, CancellationToken cancellationToken) =>
        ListAsync(VisibleRaces(userId).Where(r => r.Organizers.Any(o => o.Id == userId) ||
            r.Registrations.Any(e => e.UserId == userId)), userId, cancellationToken);

    private async Task<List<RaceDiscoveryItemDto>> ListAsync(IQueryable<Race> query, string? viewerId, CancellationToken token)
    {
        var rows = await query.AsNoTracking().Select(r => new
        {
            r.Id, r.Name, r.Category, Club = r.Club == null ? null : r.Club.Name,
            IsOrganizer = viewerId != null && r.Organizers.Any(o => o.Id == viewerId),
            Registration = r.Registrations.Where(e => e.UserId == viewerId)
                .Select(e => (RegistrationStatus?)e.Status).FirstOrDefault(),
            Schedule = new RaceSchedule(r.Status, r.StartDate, r.EndDate, r.PublishAtUtc,
                r.RegistrationStartsUtc, r.RegistrationEndsUtc, r.PreliminaryAtUtc)
        }).ToListAsync(token);
        var now = timeProvider.GetUtcNow();
        return rows.OrderBy(r => r.Schedule.Start).ThenBy(r => r.Id).Select(r =>
            new RaceDiscoveryItemDto(r.Id, r.Name, r.Category, r.Schedule.At(now), r.Schedule.Start, r.Club,
                r.IsOrganizer, r.Registration)).ToList();
    }

    public async Task<RaceDetailsDto?> GetPreviewAsync(int id, string? viewerId,
        CancellationToken cancellationToken = default)
    {
        var details = await RaceDetails(VisibleRaces(viewerId).Where(race => race.Id == id), viewerId)
            .SingleOrDefaultAsync(cancellationToken);
        return details?.At(timeProvider.GetUtcNow());
    }

    public Task<List<RaceDetailsDto>> GetDraftsAsync(string organizerId,
        CancellationToken cancellationToken = default) =>
        RaceDetails(VisibleRaces(organizerId).Where(race => race.Status == RaceStatus.Draft
                && race.Organizers.Any(user => user.Id == organizerId)).OrderByDescending(race => race.Id), organizerId)
            .ToListAsync(cancellationToken);

    public Task<RaceBannerDto?> GetBannerAsync(int id, string? viewerId,
        CancellationToken cancellationToken = default) =>
        applicationDbContext.RaceBanners.AsNoTracking()
            .Where(image => image.RaceId == id && VisibleRaces(viewerId).Any(race => race.Id == image.RaceId))
            .Select(image => new RaceBannerDto(image.Data, image.ContentType))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<List<ClubRaceSummaryDto>?> GetClubRacesAsync(int clubId, string userId,
        CancellationToken cancellationToken = default)
    {
        if (!await applicationDbContext.ClubMemberships.AnyAsync(m => m.ClubId == clubId && m.UserId == userId, cancellationToken))
            return null;
        var now = timeProvider.GetUtcNow();
        var rows = await RaceDetails(VisibleRaces(userId).Where(r => r.ClubId == clubId &&
            r.Status != RaceStatus.Draft && (r.PublishAtUtc == null || r.PublishAtUtc <= now.UtcDateTime)), userId)
            .ToListAsync(cancellationToken);
        return rows.Select(r => r.At(now)).OrderBy(r => r.StartDate).ThenBy(r => r.Id)
            .Select(r => new ClubRaceSummaryDto(r.Id, r.Name, r.Status, r.StartDate, r.CanRegister,
                r.Registration, r.RequestApproval)).ToList();
    }

    public Task<ServiceActionResult> RegisterAsync(int raceId, string userId, CancellationToken cancellationToken = default) =>
        ChangeRegistrationAsync(raceId, userId, userId, "register", cancellationToken);

    public async Task<ServiceActionResult> ChangeRegistrationAsync(int raceId, string actorId, string riderId,
        string action, CancellationToken token = default)
    {
        await using var tx = await applicationDbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        if (await LockedRace(raceId).SingleOrDefaultAsync(token) == null) return ServiceActionResult.NotFound;
        var race = await GetPreviewAsync(raceId, actorId, token);
        if (race is null || race.Status is RaceStatus.Draft or RaceStatus.Scheduled) return ServiceActionResult.NotFound;
        var self = action is "register" or "withdraw";
        if (self ? actorId != riderId : !race.IsOrganizer) return ServiceActionResult.Forbidden;

        var entry = await applicationDbContext.RaceRegistrations.SingleOrDefaultAsync(e =>
            e.RaceId == raceId && e.UserId == riderId, token);
        if (action == "register")
        {
            if (entry?.Status is RegistrationStatus.Confirmed or RegistrationStatus.Pending)
                return ServiceActionResult.Success;
            if (!race.CanRegister) return ServiceActionResult.Conflict;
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
            if (entry == null) return ServiceActionResult.NotFound;
            var next = action switch
            {
                "withdraw" when race.CanWithdraw => RegistrationStatus.Withdrawn,
                "approve" when race.BeforeStart && !race.Full && entry.Status == RegistrationStatus.Pending => RegistrationStatus.Confirmed,
                "reject" when race.BeforeStart && entry.Status == RegistrationStatus.Pending => RegistrationStatus.Rejected,
                "remove" when race.BeforeStart && entry.Status == RegistrationStatus.Confirmed => RegistrationStatus.Removed,
                _ => (RegistrationStatus?)null
            };
            if (next == null) return ServiceActionResult.Conflict;
            entry.Status = next.Value;
        }

        await applicationDbContext.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        return ServiceActionResult.Success;
    }

    public async Task<ServiceActionResult> TransitionAsync(int raceId, string actorId, string action, CancellationToken token)
    {
        await using var tx = await applicationDbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        var race = await LockedRace(raceId).SingleOrDefaultAsync(token);
        var details = await GetPreviewAsync(raceId, actorId, token);
        if (race is null || details is not { IsOrganizer: true }) return ServiceActionResult.NotFound;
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
                return ServiceActionResult.Conflict;
        }
        await applicationDbContext.SaveChangesAsync(token);
        await tx.CommitAsync(token);
        return ServiceActionResult.Success;
    }

    public async Task<List<RaceEntrantDto>?> GetEntrantsAsync(int raceId, string userId, CancellationToken token)
    {
        var race = await GetPreviewAsync(raceId, userId, token);
        if (race is not { IsOrganizer: true } || race.Status == RaceStatus.Draft) return null;
        return await applicationDbContext.RaceRegistrations.Where(e => e.RaceId == raceId &&
                (e.Status == RegistrationStatus.Confirmed || e.Status == RegistrationStatus.Pending))
            .OrderBy(e => e.RegisteredAtUtc).ThenBy(e => e.User.UserName)
            .Select(e => new RaceEntrantDto(e.UserId, e.User.DisplayName, e.User.UserName, e.Status,
                e.Race.Organizers.Any(o => o.Id == e.UserId))).ToListAsync(token);
    }

    public async Task<ServiceActionResult> RecordResultsAsync(int raceId, string userId,
        IReadOnlyList<RaceResultRequest> results, CancellationToken token)
    {
        if (results.Count == 0 || results.Any(r => r is null || string.IsNullOrWhiteSpace(r.UserId)
            || !Enum.IsDefined(r.Outcome) || (r.Outcome == FinishStatus.Finished
                ? r.Time is null || r.Time <= TimeSpan.Zero : r.Time is not null)))
            return ServiceActionResult.InvalidInput;

        await using var tx = await applicationDbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        var race = await LockedRace(raceId).SingleOrDefaultAsync(token);
        var details = await GetPreviewAsync(raceId, userId, token);
        if (race is null || details is not { IsOrganizer: true }) return ServiceActionResult.NotFound;
        if (!details.CanRecord) return ServiceActionResult.Conflict;

        var registered = await applicationDbContext.RaceRegistrations.Where(e => e.RaceId == raceId &&
            e.Status == RegistrationStatus.Confirmed).Select(e => e.UserId).ToListAsync(token);
        if (registered.Count != results.Count || !registered.ToHashSet().SetEquals(results.Select(r => r.UserId)))
            return ServiceActionResult.InvalidInput;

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
        return ServiceActionResult.Success;
    }

    public async Task<List<RaceStandingDto>?> GetStandingsAsync(int raceId, string? userId, CancellationToken token)
    {
        if (await GetPreviewAsync(raceId, userId, token) is not { HasResults: true }) return null;
        return await VisibleRaces(userId).Where(r => r.Id == raceId).SelectMany(r => r.Scores)
            .OrderBy(s => s.Placement == null).ThenBy(s => s.Placement).ThenBy(s => s.Id)
            .Select(s => new RaceStandingDto(s.UserId, s.User == null ? "Deleted rider" : s.User.DisplayName,
                s.User == null ? null : s.User.UserName, s.Placement, s.Time, s.Outcome)).ToListAsync(token);
    }

    public async Task<PaginatedResult<RaceDetailsDto>> FilterRaceSearchAsync(
        RaceSearchRequest searchFilters, string? viewerId, CancellationToken cancellationToken = default)
    {
        var matched = VisibleRaces(viewerId).Where(race => race.Status != RaceStatus.Draft &&
            (race.PublishAtUtc == null || race.PublishAtUtc <= timeProvider.GetUtcNow().UtcDateTime));

        if (!string.IsNullOrWhiteSpace(searchFilters.Search))
            matched = matched.Where(race => race.Name.Contains(searchFilters.Search));

        if (searchFilters.Type.Length > 0)
            matched = matched.Where(race => searchFilters.Type.Contains(race.Category));

        var matchedDetails = await RaceDetails(matched, viewerId).ToListAsync(cancellationToken);

        var filtered = matchedDetails.Select(race => race.At(timeProvider.GetUtcNow()))
            .Where(race => !searchFilters.Upcoming || race.BeforeStart)
            .Where(race => !searchFilters.Joinable || race.CanRegister);

        var ordered = searchFilters.OrderBy switch
        {
            RaceSortOrder.HostingDate => filtered.OrderBy(race => race.StartDate).ThenBy(race => race.Id),
            RaceSortOrder.ParticipantCount => filtered.OrderByDescending(race => race.Confirmed).ThenBy(race => race.Id),
            _ => filtered.OrderByDescending(race => race.Id)
        };
        var pageSize = searchFilters.PageSize > 0
            ? Math.Min(searchFilters.PageSize, RaceSearchRequest.MaxPageSize)
            : RaceSearchRequest.DefaultPageSize;
        return new PaginatedResult<RaceDetailsDto>(ordered.ToList(), searchFilters.Page, pageSize);
    }

    // Serialize decisions for the same race before reading the remaining seats.
    // SQLite takes a write lock at the start of the serializable transaction.
    private IQueryable<Race> LockedRace(int id) => applicationDbContext.Database.IsSqlServer()
        ? applicationDbContext.Races.FromSqlInterpolated($"SELECT * FROM [Races] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {id}")
        : applicationDbContext.Races.Where(r => r.Id == id);

    private IQueryable<Race> VisibleRaces(string? userId)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        return applicationDbContext.Races.Where(race => !race.ArchivedClubRace &&
            (race.Status == RaceStatus.Draft || race.PublishAtUtc > now
            ? userId != null && race.Organizers.Any(user => user.Id == userId)
            : race.ClubId == null || (userId != null && race.Club!.Memberships.Any(member => member.UserId == userId))));
    }

    private IQueryable<RaceDetailsDto> RaceDetails(IQueryable<Race> races, string? viewerId) =>
        races.AsNoTracking()
            .Select(race => new RaceDetailsDto
            {
                Id = race.Id,
                ClubId = race.ClubId,
                Name = race.Name,
                Category = race.Category,
                Status = race.Status,
                StartDate = race.StartDate,
                EndDate = race.EndDate,
                WhatDescription = race.WhatDescription,
                WhoDescription = race.WhoDescription,
                WhereDescription = race.WhereDescription,
                WhenDescription = race.WhenDescription,
                HasBanner = applicationDbContext.RaceBanners.Any(image => image.RaceId == race.Id),
                Schedule = new RaceSchedule(race.Status, race.StartDate, race.EndDate, race.PublishAtUtc,
                    race.RegistrationStartsUtc, race.RegistrationEndsUtc, race.PreliminaryAtUtc),
                RequestApproval = race.RequestApproval,
                Capacity = race.Capacity,
                Confirmed = race.Registrations.Count(e => e.Status == RegistrationStatus.Confirmed),
                Registration = race.Registrations.Where(e => e.UserId == viewerId)
                    .Select(e => (RegistrationStatus?)e.Status).FirstOrDefault(),
                IsOrganizer = viewerId != null && race.Organizers.Any(organizer => organizer.Id == viewerId)
            });

    private static void ApplyDetails(Race race, SaveRaceRequest request)
    {
        race.Name = request.Name.Trim();
        race.Category = request.Category;
        race.StartDate = request.StartDate.ToUniversalTime();
        race.EndDate = request.EndDate?.ToUniversalTime();
        race.WhatDescription = request.WhatDescription?.Trim();
        race.WhoDescription = request.WhoDescription?.Trim();
        race.WhereDescription = request.WhereDescription?.Trim();
        race.WhenDescription = request.WhenDescription?.Trim();
    }

    private void AddBanner(Race race, ImageUploadDto upload) =>
        applicationDbContext.RaceBanners.Add(new RaceBanner
        {
            Race = race,
            Data = upload.Data,
            ContentType = upload.ContentType
        });
}
