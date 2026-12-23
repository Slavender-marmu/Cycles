using System.Data;
using BicycleRacing.Database;
using BicycleRacing.Database.Entities;
using BicycleRacing.Database.Enums;
using BicycleRacing.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BicycleRacing.Services;

public partial class RaceService(ApplicationDbContext applicationDbContext, TimeProvider timeProvider)
{

    public async Task<int?> CreateDraftAsync(string organizerId, CreateRaceRequest request,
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

    public async Task<RaceDetailsDto?> UpdateAsync(int id, string organizerId, CreateRaceRequest request,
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

    private async Task<bool> CanUpdateAsync(int id, string organizerId, CreateRaceRequest request, CancellationToken token)
    {
        var current = await GetPreviewAsync(id, organizerId, token);
        return current is { CanEdit: true } && (current.Status == RaceStatus.Draft ||
            request.StartDate > current.Now && RaceSchedule.ValidWindow(request.StartDate.UtcDateTime,
                current.Schedule.PublishAtUtc, current.Schedule.OpensUtc, current.Schedule.ClosesUtc));
    }

    public async Task<ClubActionResult> PublishAsync(int id, string organizerId, DateTime? publishAtUtc,
        DateTime? registrationStartsUtc, DateTime? registrationEndsUtc, bool requestApproval, int? capacity,
        int? clubId, CancellationToken cancellationToken = default)
    {
        await using var transaction = await applicationDbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var race = await LockedRace(id).SingleOrDefaultAsync(r => !r.ArchivedClubRace
            && r.Organizers.Any(o => o.Id == organizerId), cancellationToken);
        if (race is null) return ClubActionResult.NotFound;
        if (clubId.HasValue && !await applicationDbContext.ClubMemberships.AnyAsync(m => m.ClubId == clubId &&
                m.UserId == organizerId && m.Role == ClubRole.Owner, cancellationToken))
            return ClubActionResult.Forbidden;
        if (race.ClubId != null && race.ClubId != clubId) return ClubActionResult.Conflict;
        if (race.Status != RaceStatus.Draft)
            return race.ClubId == clubId && race.Status == RaceStatus.Published
                ? ClubActionResult.Success : ClubActionResult.Conflict;

        var now = timeProvider.GetUtcNow();
        if (capacity <= 0 || race.StartDate <= now || publishAtUtc <= now.UtcDateTime ||
            !RaceSchedule.ValidWindow(race.StartDate.UtcDateTime, publishAtUtc, registrationStartsUtc, registrationEndsUtc))
            return ClubActionResult.InvalidInput;

        race.ClubId = clubId;
        race.Status = RaceStatus.Published;
        race.PublishAtUtc = publishAtUtc;
        race.RegistrationStartsUtc = registrationStartsUtc;
        race.RegistrationEndsUtc = registrationEndsUtc;
        race.RequestApproval = requestApproval;
        race.Capacity = capacity;
        await applicationDbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ClubActionResult.Success;
    }

    public Task<List<RaceDiscoveryItem>> DiscoverAsync(string? viewerId, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        return ListAsync(VisibleRaces(viewerId).Where(race => race.Status != RaceStatus.Draft &&
            (race.PublishAtUtc == null || race.PublishAtUtc <= now)), viewerId, cancellationToken);
    }

    public Task<List<RaceDiscoveryItem>> MyRacesAsync(string userId, CancellationToken cancellationToken) =>
        ListAsync(VisibleRaces(userId).Where(r => r.Organizers.Any(o => o.Id == userId) ||
            r.Registrations.Any(e => e.UserId == userId)), userId, cancellationToken);

    private async Task<List<RaceDiscoveryItem>> ListAsync(IQueryable<Race> query, string? viewerId, CancellationToken token)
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
            new RaceDiscoveryItem(r.Id, r.Name, r.Category, r.Schedule.At(now), r.Schedule.Start, r.Club,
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

    private static void ApplyDetails(Race race, CreateRaceRequest request)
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

    private void AddBanner(Race race, ImageUpload upload) =>
        applicationDbContext.RaceBanners.Add(new RaceBanner
        {
            Race = race,
            Data = upload.Data,
            ContentType = upload.ContentType
        });
}
