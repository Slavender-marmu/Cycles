using BicycleRacing.Database.Entities;

namespace BicycleRacing.Services.Models.Dtos;

public sealed record RaceStandingDto(string? UserId, string? DisplayName, string? Username, int? Placement, TimeSpan? Time, FinishStatus Outcome);
