using BicycleRacing.Database.Enums;

namespace BicycleRacing.Services.Models.Dtos;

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
    public bool IsOrganizer { get; init; }
    public required RaceSchedule Schedule { get; init; }
    public int? Capacity { get; init; }
    public int Confirmed { get; init; }
    public bool RequestApproval { get; init; }
    public RegistrationStatus? Registration { get; init; }
    public bool Full => Confirmed >= Capacity;
    public bool BeforeStart => Status is RaceStatus.Scheduled or RaceStatus.Published
        or RaceStatus.RegistrationOpen or RaceStatus.RegistrationClosed;
    public bool CanEdit => IsOrganizer && (BeforeStart || Status == RaceStatus.Draft);
    public bool CanRegister => Status == RaceStatus.RegistrationOpen && !Full
        && Registration is null or RegistrationStatus.Withdrawn;
    public bool CanWithdraw => (BeforeStart || Status == RaceStatus.Abandoned && Now < StartDate)
        && Registration is RegistrationStatus.Pending or RegistrationStatus.Confirmed;
    public bool HasResults => Status is RaceStatus.Preliminary or RaceStatus.Completed;
    public DateTimeOffset Now { get; init; }
    public bool CanRecord => IsOrganizer && (Status is RaceStatus.InProgress or RaceStatus.AwaitingResults
        || Status == RaceStatus.Preliminary && Now.UtcDateTime < Schedule.ConfirmationUtc);
    public bool CanConfirm => IsOrganizer && Status == RaceStatus.Preliminary && Now.UtcDateTime >= Schedule.ConfirmationUtc;
    public RaceDetailsDto At(DateTimeOffset now) => this with { Now = now, Status = Schedule.At(now) };
}
