using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace BicycleRacing.Database.Entities;

public enum FinishStatus { Finished, DNS, DNF, DSQ }

public class Score
{
    public int Id { get; set; }

    public int RaceId { get; set; }

    public Race Race { get; set; } = null!;

    public string? UserId { get; set; }
    [DeleteBehavior(DeleteBehavior.SetNull)]
    public User? User { get; set; }

    [Range(1, int.MaxValue)]
    public int? Placement { get; set; }

    public FinishStatus Outcome { get; set; }

    [Range(typeof(TimeSpan), "00:00:00", "10675199.02:48:05.4775807",
        ErrorMessage = "Finishing time cannot be negative.")]
    public TimeSpan? Time { get; set; }
}
