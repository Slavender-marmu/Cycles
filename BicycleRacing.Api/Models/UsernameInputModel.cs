using System.ComponentModel.DataAnnotations;

namespace BicycleRacing.Api.Models;

public class UsernameInputModel
{
    [Required, StringLength(32)]
    [RegularExpression(@"[A-Za-z0-9_]+", ErrorMessage = "Use only Latin letters (A-Z), numbers, and underscores.")]
    [Display(Name = "Username")]
    public string Username { get; set; } = string.Empty;
}
