using BicycleRacing.Services.Models.Dtos;

namespace BicycleRacing.Api.Models.ViewModels;

public sealed record ClubPageViewModel(ClubSummaryDto Club, string ViewerId, IReadOnlyList<ClubMemberDto> Members,
    IReadOnlyList<ClubRaceSummaryDto> Races, IReadOnlyList<RaceDetailsDto> PublishableDrafts);
