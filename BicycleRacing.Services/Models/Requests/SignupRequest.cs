namespace BicycleRacing.Services.Models.Requests;

public class SignupRequest
{
    public required string Username { get; init; }
    public required string Email { get; init; }
    public required string Password { get; init; }
}
