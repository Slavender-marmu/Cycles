using BicycleRacing.Database.Enums;

namespace BicycleRacing.Services.Models;

public sealed record RaceDiscoveryItem(int Id, string Name, RaceCategory Category, RaceStatus Status,
    DateTimeOffset StartDate, string? ClubName, bool IsOrganizer, RegistrationStatus? Registration);
