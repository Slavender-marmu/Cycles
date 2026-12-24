using BicycleRacing.Database.Enums;
using BicycleRacing.Services.Models.Enums;

namespace BicycleRacing.Services.Models.Requests;

public sealed record RaceSearchRequest
{
    public string? Search { get; init; }
    public RaceSortOrder OrderBy { get; init; } = RaceSortOrder.CreationDate;
    public RaceDifficulty[] Difficulty { get; init; } = [];
    public RaceCategory[] Type { get; init; } = [];
    public bool Upcoming { get; init; } = true;
    public bool Joinable { get; init; }
}
