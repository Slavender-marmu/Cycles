using BicycleRacing.Services.Models.Dtos;

namespace BicycleRacing.Services.Models.Results;

public sealed record ClubChatPageResult(IReadOnlyList<ClubChatMessageDto> Messages, bool HasMore);
