using BicycleRacing.Database.Enums;

namespace BicycleRacing.Database.Entities;

public class ClubMembership
{
    public int ClubId { get; set; }

    public Club Club { get; set; } = null!;

    public string UserId { get; set; } = string.Empty;

    public User User { get; set; } = null!;

    public ClubRole Role { get; set; } = ClubRole.Member;

    public DateTimeOffset JoinedAt { get; set; } = DateTimeOffset.UtcNow;
}
