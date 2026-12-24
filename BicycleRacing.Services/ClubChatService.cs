using System.Data;
using BicycleRacing.Database;
using BicycleRacing.Database.Entities;
using BicycleRacing.Services.Models.Dtos;
using BicycleRacing.Services.Models.Results;
using Microsoft.EntityFrameworkCore;

namespace BicycleRacing.Services;

public class ClubChatService(ApplicationDbContext applicationDbContext, ClubService clubService)
{
    private const int PageSize = 50;

    public async Task<ClubChatPageResult?> GetMessagesAsync(int clubId, string userId, long? before, long? after,
        CancellationToken cancellationToken = default)
    {
        if (await clubService.GetRoleAsync(clubId, userId, cancellationToken) is null)
            return null;

        var query = applicationDbContext.ClubMessages
            .Where(message => message.ClubId == clubId && message.Club.Memberships.Any(member => member.UserId == userId));

        if (before.HasValue)
            query = query.Where(message => message.Id < before.Value);

        query = after.HasValue
            ? query.Where(message => message.Id > after.Value).OrderBy(message => message.Id)
            : query.OrderByDescending(message => message.Id);

        var messages = await query.Take(PageSize + 1)
            .Select(message => new ClubChatMessageDto(message.Id, message.AuthorId,
                message.Author == null ? null : message.Author.DisplayName,
                message.Author == null ? null : message.Author.UserName, message.Text, message.SentAt))
            .ToListAsync(cancellationToken);

        var hasMore = messages.Count > PageSize;
        if (hasMore)
            messages.RemoveAt(PageSize);
        if (!after.HasValue)
            messages.Reverse();

        return new ClubChatPageResult(messages, hasMore);
    }

    public async Task<ServiceActionResult> SendAsync(int clubId, string userId, string? text,
        CancellationToken cancellationToken = default)
    {
        var message = text?.Trim();
        if (string.IsNullOrEmpty(message) || message.Length > 2000)
            return ServiceActionResult.InvalidInput;

        await using var transaction = await applicationDbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        if (await clubService.GetRoleAsync(clubId, userId, cancellationToken) is null)
            return ServiceActionResult.Forbidden;

        applicationDbContext.ClubMessages.Add(new ClubMessage { ClubId = clubId, AuthorId = userId, Text = message });
        await applicationDbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ServiceActionResult.Success;
    }
}
