namespace BicycleRacing.Api.Models.ViewModels;

public record ProfileViewModel(string Username, string? DisplayName, string? Bio, string? AvatarUrl, string? BannerUrl)
{
    public string Name => string.IsNullOrWhiteSpace(DisplayName) ? Username : DisplayName;
    public string Initial => string.IsNullOrEmpty(Name) ? "?" : Name[..1].ToUpperInvariant();
}
