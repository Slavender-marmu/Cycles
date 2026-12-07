using System.ComponentModel.DataAnnotations;

namespace BicycleRacing.Database.Entities;

public class RaceBanner
{
    public int RaceId { get; set; }

    public Race Race { get; set; } = null!;

    public byte[] Data { get; set; } = [];

    [MaxLength(32)]
    public string ContentType { get; set; } = string.Empty;
}
