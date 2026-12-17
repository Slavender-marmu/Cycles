using System.ComponentModel.DataAnnotations;
using BicycleRacing.Database.Enums;

namespace BicycleRacing.Database.Entities;

public class Race
{
    public int Id { get; set; }

    [Required]
    [StringLength(200)]
    public string Name { get; set; } = string.Empty;

    [EnumDataType(typeof(RaceCategory))]
    public RaceCategory Category { get; set; } = RaceCategory.Unspecified;

    [EnumDataType(typeof(RaceStatus))]
    public RaceStatus Status { get; set; } = RaceStatus.Draft;

    [DataType(DataType.DateTime)]
    public DateTimeOffset StartDate { get; set; }

    [DataType(DataType.DateTime)]
    public DateTimeOffset? EndDate { get; set; }

    [StringLength(4000)]
    public string? WhatDescription { get; set; }

    [StringLength(4000)]
    public string? WhoDescription { get; set; }

    [StringLength(4000)]
    public string? WhereDescription { get; set; }

    [StringLength(4000)]
    public string? WhenDescription { get; set; }

    public DateTime? PublishAtUtc { get; set; }
    public DateTime? RegistrationStartsUtc { get; set; }
    public DateTime? RegistrationEndsUtc { get; set; }
    public bool RequestApproval { get; set; }
    public int? Capacity { get; set; }
    public DateTime? PreliminaryAtUtc { get; set; }
    public bool ArchivedClubRace { get; set; }

    public int? ClubId { get; set; }

    public Club? Club { get; set; }

    public ICollection<RaceRegistration> Registrations { get; set; } = [];

    public ICollection<User> Organizers { get; set; } = [];

    public ICollection<Score> Scores { get; set; } = [];
}
