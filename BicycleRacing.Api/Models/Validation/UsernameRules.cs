namespace BicycleRacing.Api.Models.Validation;

public static class UsernameRules
{
    public const int MaxLength = 32;
    public const string Pattern = @"[A-Za-z0-9_]+";
    public const string ErrorMessage = "Use only Latin letters (A-Z), numbers, and underscores.";
}
