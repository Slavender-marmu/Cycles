using System.ComponentModel.DataAnnotations;

namespace BicycleRacing.Database.Entities;

public class Club
{
    public int Id { get; set; }

    [Required]
    [StringLength(120)]
    public string Name { get; set; } = string.Empty;

    [StringLength(1000)]
    public string? Description { get; set; }

    public ICollection<ClubMembership> Memberships { get; set; } = [];

    public ICollection<Race> Races { get; set; } = [];
}
