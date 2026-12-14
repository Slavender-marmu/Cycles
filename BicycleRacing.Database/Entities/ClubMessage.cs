using System.ComponentModel.DataAnnotations;

namespace BicycleRacing.Database.Entities;

public class ClubMessage
{
    public long Id { get; set; }

    public int ClubId { get; set; }

    public Club Club { get; set; } = null!;

    public string? AuthorId { get; set; }

    public User? Author { get; set; }

    [Required]
    [StringLength(2000)]
    public string Text { get; set; } = string.Empty;

    public DateTimeOffset SentAt { get; set; } = DateTimeOffset.UtcNow;
}
