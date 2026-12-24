using BicycleRacing.Api.Models.InputModels;
using BicycleRacing.Api.Models.ViewModels;
using BicycleRacing.Database.Entities;
using BicycleRacing.Database.Enums;
using BicycleRacing.Services;
using BicycleRacing.Services.Models.Dtos;
using BicycleRacing.Services.Models.Requests;
using BicycleRacing.Services.Models.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace BicycleRacing.Api.Controllers;

[Authorize]
[AutoValidateAntiforgeryToken]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public class RaceController(RaceService raceService, ClubService clubService, UserManager<User> userManager) : Controller
{
    [AllowAnonymous]
    [HttpGet("Races")]
    public async Task<IActionResult> Discover(CancellationToken cancellationToken) =>
        View(await raceService.DiscoverAsync(userManager.GetUserId(User), cancellationToken));

    [AllowAnonymous]
    [HttpGet("Races/Search")]
    public async Task<IActionResult> Search([FromQuery] RaceSearchInputModel model, CancellationToken cancellationToken)
    {
        var request = new RaceSearchRequest
        {
            Search = model.Search,
            OrderBy = model.OrderBy,
            Difficulty = model.Difficulty,
            Type = model.Type,
            Upcoming = model.Upcoming,
            Joinable = model.Joinable,
            Page = model.Page,
            PageSize = model.PageSize
        };

        var results = await raceService.FilterRaceSearchAsync(request, userManager.GetUserId(User), cancellationToken);
        return Request.Headers["X-Requested-With"] == "XMLHttpRequest"
            ? PartialView("_SearchResults", results)
            : View(results);
    }

    [HttpGet("Races/Mine")]
    public async Task<IActionResult> Mine(CancellationToken token)
    {
        ViewData["Mine"] = true;
        return View(nameof(Discover), await raceService.MyRacesAsync(userManager.GetUserId(User)!, token));
    }

    [HttpGet("Race/Edit")]
    public IActionResult Edit()
    {
        return View(new RaceInputModel());
    }

    [HttpPost("Race/Edit")]
    public async Task<IActionResult> Edit(RaceInputModel model, CancellationToken cancellationToken)
    {
        var request = await ReadRaceRequestAsync(model);
        if (request is null)
            return View(model);

        var userId = userManager.GetUserId(User);
        if (userId is null) return Challenge();

        var id = await raceService.CreateDraftAsync(userId, request, cancellationToken);
        return id is null ? Challenge() : RedirectToAction(nameof(Preview), new { id });
    }

    [AllowAnonymous]
    [HttpGet("Race/{id:int}")]
    public async Task<IActionResult> Preview(int id, CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        var race = await raceService.GetPreviewAsync(id, userId, cancellationToken);
        if (race is null) return userId is null ? Challenge() : NotFound();
        if (race.Status == RaceStatus.Draft && userId != null)
            ViewData["OwnedClubs"] = await clubService.GetOwnedAsync(userId, cancellationToken);
        return View(BuildPreview(race));
    }

    [HttpPost("Race/{id:int}/Publish")]
    public async Task<IActionResult> Publish(int id, RaceFinalizationInputModel model, CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        if (userId is null) return Challenge();
        if (ModelState.IsValid)
        {
            var result = await raceService.PublishAsync(id, userId, model.SchedulePublish ? model.PublishAtUtc : null,
                model.RegistrationStartsUtc, model.RegistrationEndsUtc, model.RequestApproval,
                model.Capacity, model.ClubId, cancellationToken);
            if (result == ServiceActionResult.Success) return RedirectToAction(nameof(Preview), new { id });
            if (result != ServiceActionResult.InvalidInput) return result.ToHttpResult();
            ModelState.AddModelError("", "Choose a future start and publication time. Registration must open at or after publication and close by the start.");
        }
        var race = await raceService.GetPreviewAsync(id, userId, cancellationToken);
        if (race is not { CanEdit: true, Status: RaceStatus.Draft, ClubId: null }) return NotFound();
        ViewData["OwnedClubs"] = await clubService.GetOwnedAsync(userId, cancellationToken);
        ViewData["Finalize"] = model;
        return View(nameof(Preview), BuildPreview(race));
    }

    [HttpPost("Race/{id:int}/Edit")]
    public async Task<IActionResult> Update(int id, RaceInputModel model, CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        if (userId is null) return Challenge();
        var current = await raceService.GetPreviewAsync(id, userId, cancellationToken);
        if (current?.CanEdit != true) return NotFound();

        if (current.Status != RaceStatus.Draft && model.StartDate is DateTime start &&
            (start <= current.Now.UtcDateTime || !RaceSchedule.ValidWindow(start, current.Schedule.PublishAtUtc,
                current.Schedule.OpensUtc, current.Schedule.ClosesUtc)))
            ModelState.AddModelError(nameof(model.StartDate), "Choose a future start after registration opens and no earlier than its deadline.");
        var isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";
        var request = await ReadRaceRequestAsync(model);
        if (request is null)
        {
            if (!isAjax && current.Status == RaceStatus.Draft)
                ViewData["OwnedClubs"] = await clubService.GetOwnedAsync(userId, cancellationToken);
            return isAjax
                ? UnprocessableEntity(new
                {
                    errors = ModelState.Where(entry => entry.Value!.Errors.Count > 0)
                        .ToDictionary(entry => entry.Key, entry => entry.Value!.Errors.Select(error => error.ErrorMessage).ToArray())
                })
                : View(nameof(Preview), BuildPreview(current, model));
        }

        var saved = await raceService.UpdateAsync(id, userId, request, cancellationToken);
        if (saved is null) return NotFound();
        if (!isAjax) return RedirectToAction(nameof(Preview), new { id });

        var preview = BuildPreview(saved, newBanner: request.Banner is not null);
        return Json(new
        {
            message = "Race saved.",
            race = new
            {
                saved.Name, preview.CategoryLabel, preview.StatusLabel, preview.StartDateLabel, preview.EndDateLabel,
                saved.WhatDescription, saved.WhoDescription, saved.WhereDescription, saved.WhenDescription,
                preview.BannerUrl
            }
        });
    }

    [AllowAnonymous]
    [HttpGet("Race/{id:int}/Banner")]
    public async Task<IActionResult> Banner(int id, CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        var banner = await raceService.GetBannerAsync(id, userId, cancellationToken);
        if (banner is null)
        {
            return userId is null ? Challenge() : NotFound();
        }

        Response.Headers.XContentTypeOptions = "nosniff";
        return File(banner.Data, banner.ContentType);
    }

    [AllowAnonymous]
    [HttpGet("Race/{id:int}/Tools")]
    [HttpGet("Race/{id:int}/ClubTools")]
    public async Task<IActionResult> ClubTools(int id, CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        var race = await raceService.GetPreviewAsync(id, userId, cancellationToken);
        if (race is null || race.Status == RaceStatus.Draft) return NotFound();
        var entrants = race.IsOrganizer ? await raceService.GetEntrantsAsync(id, userId!, cancellationToken) : null;
        var standings = race.HasResults ? await raceService.GetStandingsAsync(id, userId, cancellationToken) : null;
        return View(new RaceManagementViewModel(race, entrants, standings));
    }

    [HttpPost("Race/{id:int}/PublishToClub")]
    public async Task<IActionResult> PublishToClub(int id, [FromForm] int clubId, CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        if (userId is null) return Challenge();
        if (!ModelState.IsValid || clubId <= 0) return BadRequest();
        return (await raceService.PublishAsync(id, userId, null, null, null, false, null, clubId, cancellationToken)).ToHttpResult();
    }

    [HttpPost("Race/{id:int}/Register")]
    public async Task<IActionResult> Register(int id, CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        if (userId is null) return Challenge();
        return (await raceService.RegisterAsync(id, userId, cancellationToken)).ToHttpResult();
    }

    [HttpPost("Race/{id:int}/Registration")]
    public async Task<IActionResult> Registration(int id, [FromForm] string decision, [FromForm] string? riderId, CancellationToken token)
    {
        var userId = userManager.GetUserId(User)!;
        return (await raceService.ChangeRegistrationAsync(id, userId, riderId ?? userId, decision, token)).ToHttpResult();
    }

    [HttpPost("Race/{id:int}/Transition")]
    public async Task<IActionResult> Transition(int id, [FromForm] string decision, CancellationToken token)
    {
        var result = await raceService.TransitionAsync(id, userManager.GetUserId(User)!, decision, token);
        return decision == "delete" && result == ServiceActionResult.Success
            ? RedirectToAction(nameof(Mine)) : result.ToHttpResult();
    }

    [HttpGet("Race/{id:int}/Entrants")]
    public async Task<IActionResult> Entrants(int id, CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        if (userId is null) return Challenge();
        var entrants = await raceService.GetEntrantsAsync(id, userId, cancellationToken);
        return entrants is null ? NotFound() : Ok(entrants);
    }

    [HttpPost("Race/{id:int}/Results")]
    public async Task<IActionResult> RecordResults(int id, [FromBody] List<RaceResultRequest>? results,
        CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        if (userId is null) return Challenge();
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        if (results is null) return BadRequest();
        return (await raceService.RecordResultsAsync(id, userId, results, cancellationToken)).ToHttpResult();
    }

    [AllowAnonymous]
    [HttpGet("Race/{id:int}/Standings")]
    public async Task<IActionResult> Standings(int id, CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        var standings = await raceService.GetStandingsAsync(id, userId, cancellationToken);
        return standings is null ? NotFound() : Ok(standings.Select(s => s with { UserId = null }));
    }

    private RacePreviewViewModel BuildPreview(RaceDetailsDto race, RaceInputModel? postedEditor = null, bool newBanner = false)
    {
        var bannerUrl = race.HasBanner
            ? Url.Action(nameof(Banner), new { id = race.Id, version = newBanner ? Guid.NewGuid().ToString("N") : null })
            : null;
        return RacePreviewViewModel.FromDetails(race, bannerUrl, postedEditor);
    }

    private async Task<SaveRaceRequest?> ReadRaceRequestAsync(RaceInputModel model)
    {
        if (!ModelState.IsValid) return null;

        ImageUploadDto? banner = null;
        if (model.BannerImage is not null)
        {
            try
            {
                await using var stream = model.BannerImage.OpenReadStream();
                banner = await ImageUploadReader.ReadAsync(stream, model.BannerImage.Length);
            }
            catch (InvalidDataException error)
            {
                ModelState.AddModelError(nameof(model.BannerImage), error.Message);
                return null;
            }
        }

        return new SaveRaceRequest
        {
            Name = model.Name,
            Category = model.Category,
            WhatDescription = model.WhatDescription,
            WhoDescription = model.WhoDescription,
            WhereDescription = model.WhereDescription,
            WhenDescription = model.WhenDescription,
            StartDate = new DateTimeOffset(DateTime.SpecifyKind(model.StartDate!.Value, DateTimeKind.Utc)),
            EndDate = model.EndDate.HasValue
                ? new DateTimeOffset(DateTime.SpecifyKind(model.EndDate.Value, DateTimeKind.Utc))
                : null,
            Banner = banner
        };
    }
}
