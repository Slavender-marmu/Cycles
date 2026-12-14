using BicycleRacing.Services.Models;
using Microsoft.AspNetCore.Mvc;

namespace BicycleRacing.Api.Controllers;

internal static class ClubActionResults
{
    public static IActionResult ToHttpResult(this ClubActionResult result) => new StatusCodeResult(result switch
    {
        ClubActionResult.Success => StatusCodes.Status204NoContent,
        ClubActionResult.NotFound => StatusCodes.Status404NotFound,
        ClubActionResult.Forbidden => StatusCodes.Status403Forbidden,
        ClubActionResult.InvalidInput => StatusCodes.Status400BadRequest,
        ClubActionResult.Conflict => StatusCodes.Status409Conflict,
        _ => throw new ArgumentOutOfRangeException(nameof(result))
    });
}
