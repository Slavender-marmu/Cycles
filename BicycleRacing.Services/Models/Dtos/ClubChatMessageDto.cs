namespace BicycleRacing.Services.Models.Dtos;

public sealed record ClubChatMessageDto(long Id, string? AuthorId, string? AuthorDisplayName, string? AuthorUsername,
    string Text, DateTimeOffset SentAt);
