using BicycleRacing.Database.Enums;

namespace BicycleRacing.Services.Models.Dtos;

public sealed record ClubMemberDto(string UserId, string? DisplayName, string? Username, ClubRole Role);
