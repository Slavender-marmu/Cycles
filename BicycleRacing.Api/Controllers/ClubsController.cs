using BicycleRacing.Api.Models.ViewModels;
using BicycleRacing.Database.Entities;
using BicycleRacing.Database.Enums;
using BicycleRacing.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace BicycleRacing.Api.Controllers;

[Authorize]
[AutoValidateAntiforgeryToken]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
[Route("Clubs")]
public class ClubsController(
    ClubService clubService,
    RaceService raceService,
    UserManager<User> userManager,
    TimeProvider timeProvider) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        if (userId is null) return Challenge();
        return Ok(await clubService.GetDirectoryAsync(userId, cancellationToken));
    }

    [HttpGet("Browse")]
    public async Task<IActionResult> Browse(CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        if (userId is null) return Challenge();
        return View(await clubService.GetDirectoryAsync(userId, cancellationToken));
    }

    [HttpGet("{id:int}/Page")]
    public async Task<IActionResult> ClubPage(int id, CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        if (userId is null) return Challenge();
        var club = await clubService.GetClubAsync(id, userId, cancellationToken);
        if (club is null) return NotFound();
        if (club.MyRole is null)
            return View(new ClubPageViewModel(club, userId, [], [], []));

        var members = await clubService.GetMembersAsync(id, userId, cancellationToken);
        var clubRaces = await raceService.GetClubRacesAsync(id, userId, cancellationToken);
        if (members is null || clubRaces is null) return RedirectToAction(nameof(ClubPage), new { id });

        var now = timeProvider.GetUtcNow();
        var drafts = club.MyRole == ClubRole.Owner
            ? (await raceService.GetDraftsAsync(userId, cancellationToken))
                .Where(race => (race.ClubId is null || race.ClubId == id) && race.StartDate > now).ToList()
            : [];
        return View(new ClubPageViewModel(club, userId, members, clubRaces, drafts));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        if (userId is null) return Challenge();
        var club = await clubService.GetClubAsync(id, userId, cancellationToken);
        return club is null ? NotFound() : Ok(club);
    }

    [HttpGet("{id:int}/Members")]
    public async Task<IActionResult> Members(int id, CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        if (userId is null) return Challenge();
        var members = await clubService.GetMembersAsync(id, userId, cancellationToken);
        return members is null ? NotFound() : Ok(members);
    }

    [HttpGet("{id:int}/Races")]
    public async Task<IActionResult> Races(int id, CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        if (userId is null) return Challenge();
        var clubRaces = await raceService.GetClubRacesAsync(id, userId, cancellationToken);
        return clubRaces is null ? NotFound() : Ok(clubRaces);
    }

    [HttpPost("{id:int}/Join")]
    public async Task<IActionResult> Join(int id, CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        if (userId is null) return Challenge();
        return (await clubService.JoinAsync(id, userId, cancellationToken)).ToHttpResult();
    }

    [HttpPost("{id:int}/Leave")]
    public async Task<IActionResult> Leave(int id, CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        if (userId is null) return Challenge();
        return (await clubService.LeaveAsync(id, userId, cancellationToken)).ToHttpResult();
    }
}
