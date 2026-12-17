using BicycleRacing.Database.Enums;

namespace BicycleRacing.Database.Entities;

public class RaceRegistration
{
    public int RaceId { get; set; }
    public Race Race { get; set; } = null!;
    public string UserId { get; set; } = null!;
    public User User { get; set; } = null!;
    public RegistrationStatus Status { get; set; }
    // Original participant links didn't record when the rider joined.
    public DateTime? RegisteredAtUtc { get; set; }
}
