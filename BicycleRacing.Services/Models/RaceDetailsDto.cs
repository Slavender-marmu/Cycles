using BicycleRacing.Database.Enums;

namespace BicycleRacing.Services.Models;

public record RaceDetailsDto
{
    public int Id { get; init; }
    public int? ClubId { get; init; }
    public required string Name { get; init; }
    public RaceCategory Category { get; init; }
    public RaceStatus Status { get; init; }
    public DateTimeOffset StartDate { get; init; }
    public DateTimeOffset? EndDate { get; init; }
    public string? WhatDescription { get; init; }
    public string? WhoDescription { get; init; }
    public string? WhereDescription { get; init; }
    public string? WhenDescription { get; init; }
    public bool HasBanner { get; init; }
    public bool CanEdit { get; init; }
}
