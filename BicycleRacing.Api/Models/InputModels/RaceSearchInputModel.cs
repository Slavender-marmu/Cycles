using BicycleRacing.Database.Enums;
using BicycleRacing.Services.Models.Enums;

namespace BicycleRacing.Api.Models.InputModels;

public class RaceSearchInputModel
{
    public string? Search { get; set; }
    public RaceSortOrder OrderBy { get; set; } = RaceSortOrder.CreationDate;
    public RaceDifficulty[] Difficulty { get; set; } = [];
    public RaceCategory[] Type { get; set; } = [];
    public bool Upcoming { get; set; } = true;
    public bool Joinable { get; set; }
}
