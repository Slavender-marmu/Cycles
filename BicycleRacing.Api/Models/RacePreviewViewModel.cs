using System.ComponentModel.DataAnnotations;
using BicycleRacing.Database.Entities;
using BicycleRacing.Database.Enums;

namespace BicycleRacing.Api.Models;

public class RacePreviewViewModel
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;

    public string? BannerUrl { get; init; }
    public string? WhatDescription { get; init; }
    public string? WhoDescription { get; init; }
    public string? WhereDescription { get; init; }
    public string? WhenDescription { get; init; }

    [EnumDataType(typeof(RaceCategory))]
    public RaceCategory Category { get; init; }

    [EnumDataType(typeof(RaceStatus))]
    public RaceStatus Status { get; init; }

    [Display(Name = "Starts (UTC)")]
    [DisplayFormat(DataFormatString = "{0:dd MMM yyyy, HH:mm}")]
    public DateTimeOffset StartDate { get; init; }

    [Display(Name = "Ends (UTC)")]
    [DisplayFormat(DataFormatString = "{0:dd MMM yyyy, HH:mm}", NullDisplayText = "Not set")]
    public DateTimeOffset? EndDate { get; init; }

    public static RacePreviewViewModel FromRace(Race race, string? bannerUrl = null) => new()
    {
        Id = race.Id,
        Name = race.Name,
        BannerUrl = bannerUrl,
        WhatDescription = race.WhatDescription,
        WhoDescription = race.WhoDescription,
        WhereDescription = race.WhereDescription,
        WhenDescription = race.WhenDescription,
        Category = race.Category,
        Status = race.Status,
        StartDate = race.StartDate.ToUniversalTime(),
        EndDate = race.EndDate?.ToUniversalTime()
    };
}
