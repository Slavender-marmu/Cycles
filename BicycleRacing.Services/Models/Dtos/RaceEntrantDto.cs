using BicycleRacing.Database.Enums;

namespace BicycleRacing.Services.Models.Dtos;

public sealed record RaceEntrantDto(string UserId, string? DisplayName, string? Username, RegistrationStatus Status, bool IsOrganizer);
