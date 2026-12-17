using BicycleRacing.Services.Models;

namespace BicycleRacing.Api.Models;

public sealed record ClubPageViewModel(ClubSummary Club, string ViewerId, IReadOnlyList<ClubMember> Members,
    IReadOnlyList<ClubRaceSummary> Races, IReadOnlyList<RaceDetailsDto> PublishableDrafts);

public sealed record ClubRaceToolsViewModel(RaceDetailsDto Race, int? ClubId, IReadOnlyList<ClubRaceRider>? Entrants,
    IReadOnlyList<ClubRaceStanding>? Standings);
