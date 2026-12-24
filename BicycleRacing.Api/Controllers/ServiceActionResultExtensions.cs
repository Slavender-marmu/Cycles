using BicycleRacing.Services.Models.Results;
using Microsoft.AspNetCore.Mvc;

namespace BicycleRacing.Api.Controllers;

internal static class ServiceActionResultExtensions
{
    public static IActionResult ToHttpResult(this ServiceActionResult result) => new StatusCodeResult(result switch
    {
        ServiceActionResult.Success => StatusCodes.Status204NoContent,
        ServiceActionResult.NotFound => StatusCodes.Status404NotFound,
        ServiceActionResult.Forbidden => StatusCodes.Status403Forbidden,
        ServiceActionResult.InvalidInput => StatusCodes.Status400BadRequest,
        ServiceActionResult.Conflict => StatusCodes.Status409Conflict,
        _ => throw new ArgumentOutOfRangeException(nameof(result))
    });
}
