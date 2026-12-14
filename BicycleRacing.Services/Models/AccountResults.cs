namespace BicycleRacing.Services.Models;

public record AccountErrorDto(string Code, string Description);

public record SignupResult(bool Succeeded, bool RequiresConfirmation, IReadOnlyList<AccountErrorDto> Errors);

public enum LoginOutcome
{
    Failed,
    Succeeded,
    RequiresTwoFactor,
    LockedOut
}
