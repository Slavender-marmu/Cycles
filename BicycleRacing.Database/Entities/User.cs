using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace BicycleRacing.Database.Entities;

public class User : IdentityUser
{
    [PersonalData, MaxLength(80)]
    public string? DisplayName { get; set; }

    [PersonalData, MaxLength(160)]
    public string? Bio { get; set; }

    public ICollection<RaceRegistration> Registrations { get; set; } = [];

    public ICollection<Race> OrganizedRaces { get; set; } = [];

    public ICollection<User> Friends { get; set; } = [];

    public ICollection<ClubMembership> ClubMemberships { get; set; } = [];

    public ICollection<Score> Scores { get; set; } = [];
}
