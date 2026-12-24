using System.ComponentModel.DataAnnotations;
using BicycleRacing.Api.Models.Validation;

namespace BicycleRacing.Api.Models.InputModels;

public class SignupInputModel
{
    [Required, StringLength(UsernameRules.MaxLength)]
    [RegularExpression(UsernameRules.Pattern, ErrorMessage = UsernameRules.ErrorMessage)]
    public string Username { get; set; } = string.Empty;

    [Required, EmailAddress]
    [Display(Name = "Email address")]
    public string Email { get; set; } = string.Empty;

    [Required, StringLength(100, MinimumLength = 6), DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    [Required, DataType(DataType.Password), Compare(nameof(Password))]
    [Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = string.Empty;
}
