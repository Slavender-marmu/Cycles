using BicycleRacing.Database.Enums;

namespace BicycleRacing.Services.Models;

public record CreateRaceRequest
{
    public required string Name { get; init; }
    public RaceCategory Category { get; init; }
    public required DateTimeOffset StartDate { get; init; }
    public DateTimeOffset? EndDate { get; init; }
    public string? WhatDescription { get; init; }
    public string? WhoDescription { get; init; }
    public string? WhereDescription { get; init; }
    public string? WhenDescription { get; init; }
    public ImageUpload? Banner { get; init; }
}
