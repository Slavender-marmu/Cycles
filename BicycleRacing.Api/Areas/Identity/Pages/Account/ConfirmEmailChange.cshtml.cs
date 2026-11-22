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
public class ConfirmEmailChangeModel(UserManager<User> userManager, SignInManager<User> signInManager) : PageModel
{
    public string StatusMessage { get; private set; } = "Unable to change your email. Please request a new confirmation link.";

    public async Task<IActionResult> OnGetAsync(string? userId, string? email, string? code)
    {
        if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(email) || string.IsNullOrEmpty(code)) return Page();
        var user = await userManager.FindByIdAsync(userId);
        if (user is null) return Page();

        string token;
        try { token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(code)); }
        catch (FormatException) { return Page(); }

        // Identity's default UI also sets the username to the new email. Keep the handle instead.
        var result = await userManager.ChangeEmailAsync(user, email, token);
        if (!result.Succeeded) return Page();
        if (userManager.GetUserId(User) == user.Id) await signInManager.RefreshSignInAsync(user);
        StatusMessage = "Your email has been changed.";
        return Page();
    }
}
