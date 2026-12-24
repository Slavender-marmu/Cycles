using BicycleRacing.Database.Enums;

namespace BicycleRacing.Services.Models.Dtos;

public sealed record ClubRaceSummaryDto(int Id, string Name, RaceStatus Status, DateTimeOffset StartDate,
    bool CanRegister, RegistrationStatus? Registration, bool RequestApproval)
{
    public bool IsRegistered => Registration == RegistrationStatus.Confirmed;
}
