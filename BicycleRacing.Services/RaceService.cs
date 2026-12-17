using System.Data;
using BicycleRacing.Database;
using BicycleRacing.Database.Entities;
using BicycleRacing.Database.Enums;
using BicycleRacing.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace BicycleRacing.Services;

public partial class RaceService(ApplicationDbContext database, TimeProvider timeProvider)
{

    public async Task<int?> CreateDraftAsync(string organizerId, CreateRaceRequest request,
        CancellationToken cancellationToken = default)
    {
        var organizer = await database.Users.SingleOrDefaultAsync(user => user.Id == organizerId, cancellationToken);
        if (organizer is null) return null;

        var race = new Race
        {
            Status = RaceStatus.Draft,
            Organizers = [organizer]
        };

        ApplyDetails(race, request);
        database.Races.Add(race);
        if (request.Banner is not null)
            AddBanner(race, request.Banner);

        await database.SaveChangesAsync(cancellationToken);
        return race.Id;
    }

    public async Task<RaceDetailsDto?> UpdateAsync(int id, string organizerId, CreateRaceRequest request,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var race = await VisibleRaces(organizerId).SingleOrDefaultAsync(candidate => candidate.Id == id
            && candidate.Organizers.Any(organizer => organizer.Id == organizerId), cancellationToken);
        if (race is null)
            return null;

        ApplyDetails(race, request);
        if (request.Banner is not null)
        {
            var banner = await database.RaceBanners.FindAsync([id], cancellationToken);
            if (banner is null)
                AddBanner(race, request.Banner);
            else
            {
                banner.Data = request.Banner.Data;
                banner.ContentType = request.Banner.ContentType;
            }
        }

        await database.SaveChangesAsync(cancellationToken);
        var saved = await GetPreviewAsync(id, organizerId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return saved;
    }

    public async Task<bool> PublishAsync(int id, string organizerId, DateTime? publishAtUtc,
        DateTime? registrationStartsUtc, DateTime? registrationEndsUtc, bool requestApproval, CancellationToken cancellationToken = default)
    {
        var organizerRaces = database.Races.Where(race => race.Id == id && race.ClubId == null
            && race.Organizers.Any(organizer => organizer.Id == organizerId));
        var updated = await organizerRaces.Where(race => race.Status == RaceStatus.Draft)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(race => race.Status, RaceStatus.Scheduled)
                .SetProperty(race => race.PublishAtUtc, publishAtUtc)
                .SetProperty(race => race.RegistrationStartsUtc, registrationStartsUtc)
                .SetProperty(race => race.RegistrationEndsUtc, registrationEndsUtc)
                .SetProperty(race => race.RequestApproval, requestApproval), cancellationToken);

        return updated > 0 || await organizerRaces.AnyAsync(race => race.Status != RaceStatus.Draft, cancellationToken);
    }

    public async Task<List<RaceDiscoveryItem>> DiscoverAsync(string? viewerId, CancellationToken cancellationToken = default)
    {
        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        var races = await VisibleRaces(viewerId).AsNoTracking()
            .Where(race => race.Status != RaceStatus.Draft && (race.PublishAtUtc == null || race.PublishAtUtc <= utcNow))
            .Select(race => new RaceDiscoveryItem(race.Id, race.Name, race.Category, race.Status, race.StartDate,
                race.Club == null ? null : race.Club.Name))
            .ToListAsync(cancellationToken);

        var now = timeProvider.GetUtcNow();
        return races.Select(race => race.ClubName is null ? race
            : race with { Status = ClubRaceStatusAt(race.Status, race.StartDate, now) }).ToList();
    }

    public async Task<RaceDetailsDto?> GetPreviewAsync(int id, string? viewerId,
        CancellationToken cancellationToken = default)
    {
        var details = await RaceDetails(VisibleRaces(viewerId).Where(race => race.Id == id), viewerId)
            .SingleOrDefaultAsync(cancellationToken);
        return details?.ClubId is null
            ? details
            : details with { Status = ClubRaceStatusAt(details.Status, details.StartDate, timeProvider.GetUtcNow()) };
    }

    public Task<List<RaceDetailsDto>> GetDraftsAsync(string organizerId,
        CancellationToken cancellationToken = default) =>
        RaceDetails(database.Races.Where(race => race.Status == RaceStatus.Draft
                && race.Organizers.Any(user => user.Id == organizerId)).OrderByDescending(race => race.Id), organizerId)
            .ToListAsync(cancellationToken);

    public Task<RaceBannerDto?> GetBannerAsync(int id, string? viewerId,
        CancellationToken cancellationToken = default) =>
        database.RaceBanners.AsNoTracking()
            .Where(image => image.RaceId == id && VisibleRaces(viewerId).Any(race => race.Id == image.RaceId))
            .Select(image => new RaceBannerDto(image.Data, image.ContentType))
            .SingleOrDefaultAsync(cancellationToken);

    private IQueryable<Race> VisibleRaces(string? userId)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        return database.Races.Where(race => race.Status == RaceStatus.Draft || race.PublishAtUtc > now
            ? userId != null && race.Organizers.Any(user => user.Id == userId)
            : race.ClubId == null || (userId != null && race.Club!.Memberships.Any(member => member.UserId == userId)));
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
                HasBanner = database.RaceBanners.Any(image => image.RaceId == race.Id),
                CanEdit = viewerId != null && race.Organizers.Any(organizer => organizer.Id == viewerId)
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
        database.RaceBanners.Add(new RaceBanner
        {
            Race = race,
            Data = upload.Data,
            ContentType = upload.ContentType
        });
}
