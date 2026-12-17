using BicycleRacing.Database.Entities;
using BicycleRacing.Database.Enums;

namespace BicycleRacing.Services.Models;

public sealed record ClubSummary(int Id, string Name, string? Description, int MemberCount, ClubRole? MyRole);

public sealed record ClubMember(string UserId, string? DisplayName, string? Username, ClubRole Role);

public sealed record ClubRaceSummary(int Id, string Name, RaceStatus Status, DateTimeOffset StartDate,
    bool CanRegister, bool IsRegistered, RegistrationStatus? Registration, bool RequestApproval);

public sealed record ClubRaceRider(string UserId, string? DisplayName, string? Username, RegistrationStatus Status, bool IsOrganizer);

public sealed record ClubRaceResultInput(string UserId, int? Placement, TimeSpan? Time, FinishStatus Outcome = FinishStatus.Finished);

public sealed record ClubRaceStanding(string? UserId, string? DisplayName, string? Username, int? Placement, TimeSpan? Time, FinishStatus Outcome);

public sealed record ClubChatMessage(long Id, string? AuthorId, string? AuthorDisplayName, string? AuthorUsername,
    string Text, DateTimeOffset SentAt);

public sealed record ClubChatPage(IReadOnlyList<ClubChatMessage> Messages, bool HasMore);

public enum ClubActionResult
{
    Success,
    NotFound,
    Forbidden,
    InvalidInput,
    Conflict
}
