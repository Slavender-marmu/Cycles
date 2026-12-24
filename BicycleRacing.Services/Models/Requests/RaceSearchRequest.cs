using BicycleRacing.Database.Enums;
using BicycleRacing.Services.Models.Enums;

namespace BicycleRacing.Services.Models.Requests;

public sealed record RaceSearchRequest
{
    public const int DefaultPageSize = 10;
    public const int MaxPageSize = 100;

    public string? Search { get; init; }
    public RaceSortOrder OrderBy { get; init; } = RaceSortOrder.CreationDate;
    public RaceDifficulty[] Difficulty { get; init; } = [];
    public RaceCategory[] Type { get; init; } = [];
    public bool Upcoming { get; init; } = true;
    public bool Joinable { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = DefaultPageSize;
}
