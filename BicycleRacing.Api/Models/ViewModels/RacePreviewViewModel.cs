using System.ComponentModel.DataAnnotations;
using System.Reflection;
using BicycleRacing.Api.Models.InputModels;
using BicycleRacing.Services.Models.Dtos;

namespace BicycleRacing.Api.Models.ViewModels;

public class RacePreviewViewModel
{
    private const string DateFormat = "dd MMM yyyy, HH:mm";

    public required RaceDetailsDto Details { get; init; }
    public string? BannerUrl { get; init; }
    public RaceInputModel? Editor { get; init; }
    public bool OpenEditor { get; init; }
    public string CategoryLabel => EnumLabel(Details.Category);
    public string StatusLabel => EnumLabel(Details.Status);

    [Display(Name = "Starts (UTC)")]
    public string StartDateLabel => Details.StartDate.UtcDateTime.ToString(DateFormat);

    [Display(Name = "Ends (UTC)")]
    public string EndDateLabel => Details.EndDate?.UtcDateTime.ToString(DateFormat) ?? "Not set";

    public static RacePreviewViewModel FromDetails(RaceDetailsDto race, string? bannerUrl = null,
        RaceInputModel? postedEditor = null) => new()
    {
        Details = race,
        BannerUrl = bannerUrl,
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
