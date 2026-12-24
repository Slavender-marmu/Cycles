using System.ComponentModel.DataAnnotations;

namespace BicycleRacing.Api.Models.InputModels;

public class ChangeEmailInputModel
{
    [Required, EmailAddress, Display(Name = "New email address")]
    public string NewEmail { get; set; } = string.Empty;
}
