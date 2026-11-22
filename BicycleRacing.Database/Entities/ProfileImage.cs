using System.ComponentModel.DataAnnotations;

namespace BicycleRacing.Database.Entities;

public class ProfileImage
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string UserId { get; set; } = string.Empty;

    [MaxLength(10)]
    public string Kind { get; set; } = string.Empty;

    public byte[] Data { get; set; } = [];

    [MaxLength(32)]
    public string ContentType { get; set; } = string.Empty;

    public Guid Version { get; set; } = Guid.NewGuid();
}
