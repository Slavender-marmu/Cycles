using System.Text;
using System.Text.Encodings.Web;
using BicycleRacing.Api.Models.InputModels;
using BicycleRacing.Api.Models.ViewModels;
using BicycleRacing.Database.Entities;
using BicycleRacing.Services;
using BicycleRacing.Services.Models.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;

namespace BicycleRacing.Api.Areas.Identity.Pages.Account.Manage;

[Authorize]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
[RequestSizeLimit(10 * 1024 * 1024)]
[RequestFormLimits(MultipartBodyLengthLimit = 10 * 1024 * 1024)]
public class IndexModel(UserManager<User> userManager, SignInManager<User> signInManager, IEmailSender emailSender,
    ProfileImageService profileImageService) : PageModel
{
    public ProfileInputModel Profile { get; set; } = new();
    public CustomizationInputModel Customization { get; set; } = new();
    public ProfileViewModel ProfileView { get; private set; } = new("", null, null, null, null);
    public ChangeEmailInputModel Email { get; set; } = new();
    public ChangePasswordInputModel Password { get; set; } = new();
    public string CurrentEmail { get; private set; } = string.Empty;
    public bool EmailConfirmed { get; private set; }
    public bool HasPassword { get; private set; }
    public bool TwoFactorEnabled { get; private set; }
    public bool HasAuthenticator { get; private set; }
    public bool IsBrowserRemembered { get; private set; }
    public int RecoveryCodesLeft { get; private set; }
    public IList<UserLoginInfo> ExternalLogins { get; private set; } = [];
    public bool HasExternalProviders { get; private set; }
    [TempData] public string? StatusMessage { get; set; }

    public async Task<IActionResult> OnGetAsync()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null) return NotFound();
        await LoadAsync(user);
        return Page();
    }

    public async Task<IActionResult> OnGetProfileImageAsync(string kind)
    {
        if (kind is not ("avatar" or "banner")) return NotFound();
        var userId = userManager.GetUserId(User);
        if (userId is null) return NotFound();
        var image = await profileImageService.GetAsync(userId, kind);
        if (image is null) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(image.Data, image.ContentType);
    }

    public async Task<IActionResult> OnPostValidateAsync(string field)
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null) return NotFound();

        switch (field)
        {
            case "Profile.Username" or "Profile.PhoneNumber":
                await TryUpdateModelAsync(Profile, nameof(Profile));
                break;
            case "Customization.DisplayName" or "Customization.Bio":
                await TryUpdateModelAsync(Customization, nameof(Customization));
                break;
            case "Email.NewEmail":
                await TryUpdateModelAsync(Email, nameof(Email));
                break;
            case "Password.CurrentPassword" or "Password.NewPassword" or "Password.ConfirmPassword":
                await TryUpdateModelAsync(Password, nameof(Password));
                break;
            default:
                return BadRequest();
        }

        var errors = ModelState[field]?.Errors.Select(error => error.ErrorMessage).ToList() ?? [];
        if (errors.Count == 0)
        {
            switch (field)
            {
                case "Profile.Username":
                    var owner = await userManager.FindByNameAsync(Profile.Username);
                    if (owner is not null && owner.Id != user.Id) errors.Add("This username is already taken.");
                    break;
                case "Email.NewEmail":
                    var emailOwner = await userManager.FindByEmailAsync(Email.NewEmail);
                    if (emailOwner is not null && emailOwner.Id != user.Id) errors.Add("This email address is already taken.");
                    break;
                case "Password.CurrentPassword":
                    if (!await userManager.CheckPasswordAsync(user, Password.CurrentPassword)) errors.Add("The current password is incorrect.");
                    break;
                case "Password.NewPassword":
                    foreach (var passwordValidator in userManager.PasswordValidators)
                    {
                        var result = await passwordValidator.ValidateAsync(userManager, user, Password.NewPassword);
                        errors.AddRange(result.Errors.Select(error => error.Description));
                    }
                    break;
            }
        }
        // Remote validation inserts HTML; return encoded messages, including any custom validator text.
        return new JsonResult(errors.Count == 0 ? (object)true : HtmlEncoder.Default.Encode(string.Join(" ", errors)));
    }

    public async Task<IActionResult> OnPostProfileAsync()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null) return NotFound();
        if (!await TryUpdateModelAsync(Profile, nameof(Profile))) return await ValidationErrorsAsync(user);

        user.UserName = Profile.Username;
        // Save all profile changes together, using Identity's normalization and uniqueness checks.
        var result = user.PhoneNumber != Profile.PhoneNumber
            ? await userManager.SetPhoneNumberAsync(user, Profile.PhoneNumber)
            : await userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                var field = error.Code is "DuplicateUserName" or "InvalidUserName" ? "Profile.Username" : "Profile";
                ModelState.AddModelError(field, error.Description);
            }
            return await ValidationErrorsAsync(user);
        }
        await signInManager.RefreshSignInAsync(user);
        return Saved("Profile saved.", "profile", user.UserName, await BuildProfileViewAsync(user));
    }

    public async Task<IActionResult> OnPostCustomizationAsync()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null) return NotFound();
        if (!await TryUpdateModelAsync(Customization, nameof(Customization))) return await ValidationErrorsAsync(user);

        var avatar = await ReadImageAsync(Customization.ProfilePicture, Customization.RemoveProfilePicture, "Customization.ProfilePicture");
        var banner = await ReadImageAsync(Customization.BannerImage, Customization.RemoveBannerImage, "Customization.BannerImage");
        if (!ModelState.IsValid) return await ValidationErrorsAsync(user);

        user.DisplayName = Customization.DisplayName;
        user.Bio = Customization.Bio;
        await profileImageService.StageUpdateAsync(user.Id, "avatar", avatar, Customization.RemoveProfilePicture);
        await profileImageService.StageUpdateAsync(user.Id, "banner", banner, Customization.RemoveBannerImage);
        // Identity and image storage use the same DbContext, so this saves them atomically.
        var result = await userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
                ModelState.AddModelError(nameof(Customization), error.Description);
            return await ValidationErrorsAsync(user);
        }
        return Saved("Customization saved.", "display-name", profile: await BuildProfileViewAsync(user));
    }

    private async Task<ImageUploadDto?> ReadImageAsync(IFormFile? file, bool remove, string field)
    {
        if (file is null) return null;
        if (remove)
        {
            ModelState.AddModelError(field, "Choose a new image or remove the current one, then save.");
            return null;
        }
        try
        {
            await using var stream = file.OpenReadStream();
            return await ImageUploadReader.ReadAsync(stream, file.Length);
        }
        catch (InvalidDataException error)
        {
            ModelState.AddModelError(field, error.Message);
            return null;
        }
    }

    private async Task<ProfileViewModel> BuildProfileViewAsync(User user)
    {
        var versions = await profileImageService.GetVersionsAsync(user.Id);
        string? ImageUrl(string kind) => versions.TryGetValue(kind, out var version)
            ? Url.Page("Index", "ProfileImage", new { kind, v = version.ToString("N") }) : null;
        return new(user.UserName ?? "", user.DisplayName, user.Bio,
            ImageUrl("avatar"), ImageUrl("banner"));
    }

    public async Task<IActionResult> OnPostEmailAsync()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null) return NotFound();
        if (!await TryUpdateModelAsync(Email, nameof(Email))) return await ValidationErrorsAsync(user);

        var owner = await userManager.FindByEmailAsync(Email.NewEmail);
        if (owner is not null && owner.Id != user.Id)
        {
            ModelState.AddModelError("Email.NewEmail", "This email address is already taken.");
            return await ValidationErrorsAsync(user);
        }
        if (string.Equals(user.Email, Email.NewEmail, StringComparison.OrdinalIgnoreCase))
            return Saved("This is already your email address.", "email");

        var code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(
            await userManager.GenerateChangeEmailTokenAsync(user, Email.NewEmail)));
        var callback = Url.Page("/Account/ConfirmEmailChange", null,
            new { userId = user.Id, email = Email.NewEmail, code }, Request.Scheme)!;
        await emailSender.SendEmailAsync(Email.NewEmail, "Confirm your email change",
            $"Confirm your new email by <a href='{HtmlEncoder.Default.Encode(callback)}'>clicking here</a>.");
        return Saved("Confirmation sent. Follow the link in your new email to finish the change.", "email");
    }

    public async Task<IActionResult> OnPostSendVerificationAsync()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null || user.Email is null) return NotFound();
        var code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(await userManager.GenerateEmailConfirmationTokenAsync(user)));
        var callback = Url.Page("/Account/ConfirmEmail", null, new { userId = user.Id, code }, Request.Scheme)!;
        await emailSender.SendEmailAsync(user.Email, "Confirm your email",
            $"Confirm your email by <a href='{HtmlEncoder.Default.Encode(callback)}'>clicking here</a>.");
        return Saved("Verification email sent.", "email");
    }

    public async Task<IActionResult> OnPostPasswordAsync()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null) return NotFound();
        if (!await TryUpdateModelAsync(Password, nameof(Password))) return await ValidationErrorsAsync(user);
        var result = await userManager.ChangePasswordAsync(user, Password.CurrentPassword, Password.NewPassword);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                var field = error.Code == "PasswordMismatch" ? "Password.CurrentPassword" : "Password.NewPassword";
                ModelState.AddModelError(field, error.Description);
            }
            return await ValidationErrorsAsync(user);
        }
        await signInManager.RefreshSignInAsync(user);
        return Saved("Password changed.", "password");
    }

    public async Task<IActionResult> OnPostForgetBrowserAsync()
    {
        await signInManager.ForgetTwoFactorClientAsync();
        return Saved("This browser will ask for a two-factor code on your next login.", "two-factor");
    }

    private async Task LoadAsync(User user)
    {
        Profile = new() { Username = user.UserName ?? "", PhoneNumber = user.PhoneNumber };
        Customization = new() { DisplayName = user.DisplayName, Bio = user.Bio };
        ProfileView = await BuildProfileViewAsync(user);
        CurrentEmail = user.Email ?? "";
        EmailConfirmed = user.EmailConfirmed;
        HasPassword = await userManager.HasPasswordAsync(user);
        TwoFactorEnabled = await userManager.GetTwoFactorEnabledAsync(user);
        HasAuthenticator = !string.IsNullOrEmpty(await userManager.GetAuthenticatorKeyAsync(user));
        IsBrowserRemembered = await signInManager.IsTwoFactorClientRememberedAsync(user);
        RecoveryCodesLeft = await userManager.CountRecoveryCodesAsync(user);
        ExternalLogins = await userManager.GetLoginsAsync(user);
        HasExternalProviders = (await signInManager.GetExternalAuthenticationSchemesAsync()).Any();
        ViewData["HasExternalLogins"] = HasExternalProviders || ExternalLogins.Count > 0;
    }

    private async Task<IActionResult> ValidationErrorsAsync(User user)
    {
        if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            return new UnprocessableEntityObjectResult(new
            {
                errors = ModelState.Where(entry => entry.Value!.Errors.Count > 0)
                    .ToDictionary(entry => entry.Key, entry => entry.Value!.Errors.Select(error => error.ErrorMessage).ToArray())
            });
        await LoadAsync(user);
        return Page();
    }

    private IActionResult Saved(string message, string section, string? username = null, ProfileViewModel? profile = null)
    {
        if (Request.Headers["X-Requested-With"] == "XMLHttpRequest") return new JsonResult(new { message, username, profile });
        StatusMessage = section is "email" or "two-factor" ? message : null;
        return LocalRedirect(Url.Page("/Account/Manage/Index") + "#" + section);
    }
}
