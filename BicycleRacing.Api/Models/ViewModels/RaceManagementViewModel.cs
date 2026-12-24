using BicycleRacing.Services.Models.Dtos;

namespace BicycleRacing.Api.Models.ViewModels;

public sealed record RaceManagementViewModel(
    RaceDetailsDto Race,
    IReadOnlyList<RaceEntrantDto>? Entrants,
    IReadOnlyList<RaceStandingDto>? Standings);
