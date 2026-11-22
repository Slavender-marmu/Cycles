using System.Text;
using BicycleRacing.Database.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;

namespace BicycleRacing.Api.Areas.Identity.Pages.Account;

[AllowAnonymous]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public class ConfirmEmailModel(UserManager<User> userManager, SignInManager<User> signInManager) : PageModel
{
    public string StatusMessage { get; private set; } = "Unable to confirm your email. Please request a new confirmation email.";
    public string ReturnUrl { get; private set; } = "/";

    public async Task<IActionResult> OnGetAsync(string? userId, string? code, string? returnUrl = null)
    {
        ReturnUrl = returnUrl ?? Url.Content("~/");
        if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(code))
        {
            return Page();
        }

        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return Page();
        }

        // A confirmation link must not become a reusable login link.
        if (await userManager.IsEmailConfirmedAsync(user))
        {
            StatusMessage = "Your email is already confirmed. Please log in.";
            return Page();
        }

        string token;
        try
        {
            token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(code));
        }
        catch (FormatException)
        {
            return Page();
        }

        var result = await userManager.ConfirmEmailAsync(user, token);
        if (!result.Succeeded)
        {
            return Page();
        }

        // Existing accounts may have lockout or two-factor authentication enabled.
        if (!await signInManager.CanSignInAsync(user)
            || (userManager.SupportsUserLockout && await userManager.IsLockedOutAsync(user))
            || await signInManager.IsTwoFactorEnabledAsync(user))
        {
            StatusMessage = "Your email is confirmed. Please log in to continue.";
            return Page();
        }

        await signInManager.SignInAsync(user, isPersistent: false);
        return LocalRedirect(ReturnUrl);
    }
}
