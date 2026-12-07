using BicycleRacing.Api.Models;
using BicycleRacing.Database;
using BicycleRacing.Database.Entities;
using BicycleRacing.Database.Enums;
using BicycleRacing.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BicycleRacing.Api.Controllers;

[Authorize]
[AutoValidateAntiforgeryToken]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public class RaceController(ApplicationDbContext database, UserManager<User> userManager) : Controller
{
    [HttpGet("Race/Edit")]
    public IActionResult Edit()
    {
        return View(new RaceInputModel());
    }

    [HttpPost("Race/Edit")]
    public async Task<IActionResult> Edit(RaceInputModel model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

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
                return View(model);
            }
        }

        var organizer = await userManager.GetUserAsync(User);
        if (organizer is null)
        {
            return Challenge();
        }

        var race = new Race
        {
            Name = model.Name.Trim(),
            Category = model.Category,
            Status = RaceStatus.Draft,
            WhatDescription = model.WhatDescription?.Trim(),
            WhoDescription = model.WhoDescription?.Trim(),
            WhereDescription = model.WhereDescription?.Trim(),
            WhenDescription = model.WhenDescription?.Trim(),
            StartDate = new DateTimeOffset(DateTime.SpecifyKind(model.StartDate!.Value, DateTimeKind.Utc)),
            EndDate = model.EndDate.HasValue
                ? new DateTimeOffset(DateTime.SpecifyKind(model.EndDate.Value, DateTimeKind.Utc))
                : null,
            Organizers = [organizer]
        };

        database.Races.Add(race);
        if (banner is not null)
        {
            database.RaceBanners.Add(new RaceBanner
            {
                Race = race,
                Data = banner.Data,
                ContentType = banner.ContentType
            });
        }
        await database.SaveChangesAsync(cancellationToken);

        return RedirectToAction(nameof(Preview), new { id = race.Id });
    }

    [HttpGet("Race/{id:int}")]
    public async Task<IActionResult> Preview(int id, CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        var race = await database.Races.AsNoTracking()
            .SingleOrDefaultAsync(race => race.Id == id && race.Organizers.Any(user => user.Id == userId),
                cancellationToken);
        if (race is null)
        {
            return NotFound();
        }

        var hasBanner = await database.RaceBanners.AnyAsync(image => image.RaceId == id, cancellationToken);
        var bannerUrl = hasBanner ? Url.Action(nameof(Banner), new { id }) : null;
        return View(RacePreviewViewModel.FromRace(race, bannerUrl));
    }

    [HttpGet("Race/{id:int}/Banner")]
    public async Task<IActionResult> Banner(int id, CancellationToken cancellationToken)
    {
        var userId = userManager.GetUserId(User);
        var banner = await database.RaceBanners.AsNoTracking()
            .SingleOrDefaultAsync(image => image.RaceId == id && image.Race.Organizers.Any(user => user.Id == userId),
                cancellationToken);
        if (banner is null)
        {
            return NotFound();
        }

        Response.Headers.XContentTypeOptions = "nosniff";
        return File(banner.Data, banner.ContentType);
    }
}
