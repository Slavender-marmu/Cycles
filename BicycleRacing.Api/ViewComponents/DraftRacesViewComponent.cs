using BicycleRacing.Api.Models;
using BicycleRacing.Database.Entities;
using BicycleRacing.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace BicycleRacing.Api.ViewComponents;

// Temporary home-page listing. Remove its invocation from Home/Index to remove the placeholder.
public class DraftRacesViewComponent(RaceService raceService, UserManager<User> userManager) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        var userId = userManager.GetUserId(UserClaimsPrincipal);
        if (User.Identity?.IsAuthenticated != true || userId is null)
        {
            return Content(string.Empty);
        }

        var drafts = await raceService.GetDraftsAsync(userId, HttpContext.RequestAborted);

        return View(drafts.Select(race => RacePreviewViewModel.FromDetails(race)).ToList());
    }
}
