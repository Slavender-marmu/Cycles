using BicycleRacing.Database.Entities;
using BicycleRacing.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace BicycleRacing.Api.Controllers;

[Authorize]
[AutoValidateAntiforgeryToken]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public class FriendsController(FriendshipService friendships, UserManager<User> users) : Controller
{
    [HttpPost("Friends")]
    public async Task<IActionResult> AddFriend([FromForm] string? friendId, CancellationToken cancellationToken)
    {
        var userId = users.GetUserId(User);
        if (userId is null) return Challenge();
        if (string.IsNullOrWhiteSpace(friendId)) return BadRequest();

        try
        {
            await friendships.AddFriendAsync(userId, friendId, cancellationToken);
            return NoContent();
        }
        catch (ArgumentException error) when (error.ParamName == nameof(friendId))
        {
            return BadRequest();
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
    }
}
