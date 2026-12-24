using BicycleRacing.Api.Models.InputModels;

namespace BicycleRacing.Api.Models.ViewModels;

public class EnterAccountViewModel
{
    public string? ReturnUrl { get; set; }
    public SignupInputModel Signup { get; set; } = new();
    public LoginInputModel Login { get; set; } = new();
}
