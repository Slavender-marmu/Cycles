using BicycleRacing.Api.Models;
using BicycleRacing.Database.Entities;
using BicycleRacing.Database.Enums;
using BicycleRacing.Services;
using BicycleRacing.Services.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace BicycleRacing.Api.Controllers;

[Authorize]
[AutoValidateAntiforgeryToken]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public class RaceController(RaceService raceService, UserManager<User> userManager) : Controller
{
    [AllowAnonymous]
    [HttpGet("Races")]
    public async Task<IActionResult> Discover(CancellationToken cancellationToken) =>
        View(await raceService.DiscoverAsync(userManager.GetUserId(User), cancellationToken));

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
        return View(BuildPreview(race));
    }

    [HttpPost("Race/{id:int}/Publish")]
    public async Task<IActionResult> Publish(int id, RaceFinalizationModel model, CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        if (userId is null) return Challenge();
        if (!ModelState.IsValid)
        {
            var race = await raceService.GetPreviewAsync(id, userId, cancellationToken);
            if (race is not { CanEdit: true, Status: RaceStatus.Draft, ClubId: null }) return NotFound();
            ViewData["Finalize"] = model;
            return View(nameof(Preview), BuildPreview(race));
        }

        if (!await raceService.PublishAsync(id, userId, model.SchedulePublish ? model.PublishAtUtc : null,
                model.RegistrationStartsUtc, model.RegistrationEndsUtc, model.RequestApproval, cancellationToken))
            return NotFound();
        return RedirectToAction(nameof(Preview), new { id });
    }

    [HttpPost("Race/{id:int}/Edit")]
    public async Task<IActionResult> Update(int id, RaceInputModel model, CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        if (userId is null) return Challenge();
        var current = await raceService.GetPreviewAsync(id, userId, cancellationToken);
        if (current?.CanEdit != true) return NotFound();

        var isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";
        var request = await ReadRaceRequestAsync(model);
        if (request is null)
        {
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
                preview.Name, preview.CategoryLabel, preview.StatusLabel, preview.StartDateLabel, preview.EndDateLabel,
                preview.WhatDescription, preview.WhoDescription, preview.WhereDescription, preview.WhenDescription,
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

    [HttpGet("Race/{id:int}/ClubTools")]
    public async Task<IActionResult> ClubTools(int id, CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        if (userId is null) return Challenge();
        var race = await raceService.GetPreviewAsync(id, userId, cancellationToken);
        if (race?.ClubId is not int clubId || race.Status == RaceStatus.Draft) return NotFound();

        var entrants = race.Status is RaceStatus.RegistrationClosed or RaceStatus.InProgress
            ? await raceService.GetClubRaceEntrantsAsync(id, userId, cancellationToken)
            : null;
        var standings = race.Status == RaceStatus.Completed
            ? await raceService.GetClubRaceStandingsAsync(id, userId, cancellationToken)
            : null;
        return View(new ClubRaceToolsViewModel(race, clubId, entrants, standings));
    }

    [HttpPost("Race/{id:int}/PublishToClub")]
    public async Task<IActionResult> PublishToClub(int id, [FromForm] int clubId, CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        if (userId is null) return Challenge();
        if (!ModelState.IsValid || clubId <= 0) return BadRequest();
        return (await raceService.PublishForClubAsync(id, clubId, userId, cancellationToken)).ToHttpResult();
    }

    [HttpPost("Race/{id:int}/Register")]
    public async Task<IActionResult> Register(int id, CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        if (userId is null) return Challenge();
        return (await raceService.RegisterAsync(id, userId, cancellationToken)).ToHttpResult();
    }

    [HttpGet("Race/{id:int}/Entrants")]
    public async Task<IActionResult> Entrants(int id, CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        if (userId is null) return Challenge();
        var entrants = await raceService.GetClubRaceEntrantsAsync(id, userId, cancellationToken);
        return entrants is null ? NotFound() : Ok(entrants);
    }

    [HttpPost("Race/{id:int}/Results")]
    public async Task<IActionResult> RecordResults(int id, [FromBody] List<ClubRaceResultInput>? results,
        CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        if (userId is null) return Challenge();
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        if (results is null) return BadRequest();
        return (await raceService.RecordClubRaceResultsAsync(id, userId, results, cancellationToken)).ToHttpResult();
    }

    [HttpGet("Race/{id:int}/Standings")]
    public async Task<IActionResult> Standings(int id, CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        if (userId is null) return Challenge();
        var standings = await raceService.GetClubRaceStandingsAsync(id, userId, cancellationToken);
        return standings is null ? NotFound() : Ok(standings);
    }

    private RacePreviewViewModel BuildPreview(RaceDetailsDto race, RaceInputModel? postedEditor = null, bool newBanner = false)
    {
        var bannerUrl = race.HasBanner
            ? Url.Action(nameof(Banner), new { id = race.Id, version = newBanner ? Guid.NewGuid().ToString("N") : null })
            : null;
        return RacePreviewViewModel.FromDetails(race, bannerUrl, postedEditor);
    }

    private async Task<CreateRaceRequest?> ReadRaceRequestAsync(RaceInputModel model)
    {
        if (!ModelState.IsValid) return null;

        ImageUpload? banner = null;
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

        return new CreateRaceRequest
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
