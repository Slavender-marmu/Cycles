using System.ComponentModel.DataAnnotations;

namespace BicycleRacing.Api.Models.InputModels;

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
