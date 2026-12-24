using BicycleRacing.Database.Enums;

namespace BicycleRacing.Services.Models.Dtos;

public sealed record RaceDiscoveryItemDto(int Id, string Name, RaceCategory Category, RaceStatus Status,
    DateTimeOffset StartDate, string? ClubName, bool IsOrganizer, RegistrationStatus? Registration);
