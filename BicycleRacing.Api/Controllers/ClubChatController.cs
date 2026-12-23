using BicycleRacing.Database.Entities;
using BicycleRacing.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace BicycleRacing.Api.Controllers;

[Authorize]
[AutoValidateAntiforgeryToken]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
[Route("Clubs/{id:int}/Chat")]
public class ClubChatController(ClubChatService clubChatService, UserManager<User> userManager) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Messages(int id, [FromQuery] long? before, [FromQuery] long? after,
        CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        if (userId is null) return Challenge();
        if (!ModelState.IsValid || before is <= 0 || after is <= 0 || (before.HasValue && after.HasValue))
            return BadRequest("Use one positive message cursor.");

        var page = await clubChatService.GetMessagesAsync(id, userId, before, after, cancellationToken);
        return page is null ? NotFound() : Ok(page);
    }

    [HttpPost]
    public async Task<IActionResult> Send(int id, [FromForm] string? text, CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        if (userId is null) return Challenge();
        return (await clubChatService.SendAsync(id, userId, text, cancellationToken)).ToHttpResult();
    }
}
