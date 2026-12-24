using BicycleRacing.Database.Enums;

namespace BicycleRacing.Services.Models.Dtos;

public sealed record ClubSummaryDto(int Id, string Name, string? Description, int MemberCount, ClubRole? MyRole);
