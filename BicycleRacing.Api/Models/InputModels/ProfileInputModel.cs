using System.ComponentModel.DataAnnotations;
using BicycleRacing.Api.Models.Validation;

namespace BicycleRacing.Api.Models.InputModels;

public class ProfileInputModel
{
    [Required, StringLength(UsernameRules.MaxLength)]
    [RegularExpression(UsernameRules.Pattern, ErrorMessage = UsernameRules.ErrorMessage)]
    public string Username { get; set; } = string.Empty;

    [Phone, Display(Name = "Phone number")]
    public string? PhoneNumber { get; set; }
}
