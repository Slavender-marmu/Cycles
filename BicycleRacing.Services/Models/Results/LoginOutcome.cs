namespace BicycleRacing.Services.Models.Results;

public enum LoginOutcome
{
    Failed,
    Succeeded,
    RequiresTwoFactor,
    LockedOut
}
