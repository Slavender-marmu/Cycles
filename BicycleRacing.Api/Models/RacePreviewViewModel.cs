using System.ComponentModel.DataAnnotations;
using System.Reflection;
using BicycleRacing.Database.Enums;
using BicycleRacing.Services.Models;

namespace BicycleRacing.Api.Models;

public class RacePreviewViewModel
{
    private const string DateFormat = "dd MMM yyyy, HH:mm";

    public required RaceDetailsDto Details { get; init; }
    public int Id { get; init; }
    public int? ClubId { get; init; }
    public string Name { get; init; } = string.Empty;

    public string? BannerUrl { get; init; }
    public string? WhatDescription { get; init; }
    public string? WhoDescription { get; init; }
    public string? WhereDescription { get; init; }
    public string? WhenDescription { get; init; }
    public RaceInputModel? Editor { get; init; }
    public bool OpenEditor { get; init; }
    public string CategoryLabel => EnumLabel(Category);
    public string StatusLabel => EnumLabel(Status);

    [EnumDataType(typeof(RaceCategory))]
    public RaceCategory Category { get; init; }

    [EnumDataType(typeof(RaceStatus))]
    public RaceStatus Status { get; init; }

    [Display(Name = "Starts (UTC)")]
    [DisplayFormat(DataFormatString = "{0:" + DateFormat + "}")]
    public DateTimeOffset StartDate { get; init; }

    [Display(Name = "Ends (UTC)")]
    [DisplayFormat(DataFormatString = "{0:" + DateFormat + "}", NullDisplayText = "Not set")]
    public DateTimeOffset? EndDate { get; init; }

    public string StartDateLabel => StartDate.ToString(DateFormat);
    public string EndDateLabel => EndDate?.ToString(DateFormat) ?? "Not set";

    public static RacePreviewViewModel FromDetails(RaceDetailsDto race, string? bannerUrl = null,
        RaceInputModel? postedEditor = null) => new()
    {
        Details = race,
        Id = race.Id,
        ClubId = race.ClubId,
        Name = race.Name,
        BannerUrl = bannerUrl,
        WhatDescription = race.WhatDescription,
        WhoDescription = race.WhoDescription,
        WhereDescription = race.WhereDescription,
        WhenDescription = race.WhenDescription,
        Category = race.Category,
        Status = race.Status,
        StartDate = race.StartDate.ToUniversalTime(),
        EndDate = race.EndDate?.ToUniversalTime(),
        Editor = race.CanEdit ? BuildEditor(race, bannerUrl, postedEditor) : null,
        OpenEditor = postedEditor is not null
    };

    private static RaceInputModel BuildEditor(RaceDetailsDto race, string? bannerUrl, RaceInputModel? postedEditor)
    {
        var editor = postedEditor ?? new RaceInputModel
        {
            Name = race.Name,
            Category = race.Category,
            StartDate = race.StartDate.UtcDateTime,
            EndDate = race.EndDate?.UtcDateTime,
            WhatDescription = race.WhatDescription,
            WhoDescription = race.WhoDescription,
            WhereDescription = race.WhereDescription,
            WhenDescription = race.WhenDescription
        };
        editor.ExistingBannerUrl = bannerUrl;
        return editor;
    }

    private static string EnumLabel<T>(T value) where T : struct, Enum =>
        typeof(T).GetField(value.ToString())?.GetCustomAttribute<DisplayAttribute>()?.GetName() ?? value.ToString();
}
