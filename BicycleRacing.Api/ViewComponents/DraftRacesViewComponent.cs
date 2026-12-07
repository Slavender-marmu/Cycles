using BicycleRacing.Api.Models;
using BicycleRacing.Database;
using BicycleRacing.Database.Entities;
using BicycleRacing.Database.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BicycleRacing.Api.ViewComponents;

// Temporary home-page listing. Remove its invocation from Home/Index to remove the placeholder.
public class DraftRacesViewComponent(ApplicationDbContext database, UserManager<User> userManager) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        var userId = userManager.GetUserId(UserClaimsPrincipal);
        if (User.Identity?.IsAuthenticated != true || userId is null)
        {
            return Content(string.Empty);
        }

        var races = await database.Races.AsNoTracking()
            .Where(race => race.Status == RaceStatus.Draft && race.Organizers.Any(user => user.Id == userId))
            .OrderByDescending(race => race.Id)
            .ToListAsync(HttpContext.RequestAborted);

        return View(races.Select(race => RacePreviewViewModel.FromRace(race)).ToList());
    }
}
