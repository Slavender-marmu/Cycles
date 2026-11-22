using System.ComponentModel.DataAnnotations;

namespace BicycleRacing.Api.Models;

public class ProfileInputModel : UsernameInputModel
{
    [Phone, Display(Name = "Phone number")]
    public string? PhoneNumber { get; set; }
}

public class CustomizationInputModel
{
    [StringLength(80)]
    [RegularExpression(@"[\x20-\x7E]*", ErrorMessage = "Use only printable ASCII characters (letters, numbers, spaces, and punctuation).")]
    [Display(Name = "Display name")]
    public string? DisplayName { get; set; }

    [StringLength(160), Display(Name = "Bio")]
    public string? Bio { get; set; }

    [Display(Name = "Profile picture")]
    public IFormFile? ProfilePicture { get; set; }

    [Display(Name = "Banner image")]
    public IFormFile? BannerImage { get; set; }

    public bool RemoveProfilePicture { get; set; }
    public bool RemoveBannerImage { get; set; }
}

public class ChangeEmailInputModel
{
    [Required, EmailAddress, Display(Name = "New email address")]
    public string NewEmail { get; set; } = string.Empty;
}

public class ChangePasswordInputModel
{
    [Required, DataType(DataType.Password), Display(Name = "Current password")]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required, StringLength(100, MinimumLength = 6), DataType(DataType.Password)]
    [Display(Name = "New password")]
    public string NewPassword { get; set; } = string.Empty;

    [Required, DataType(DataType.Password), Compare(nameof(NewPassword))]
    [Display(Name = "Confirm new password")]
    public string ConfirmPassword { get; set; } = string.Empty;
}
