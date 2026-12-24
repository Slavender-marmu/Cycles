using System.Text;
using System.Text.Encodings.Web;
using BicycleRacing.Database.Entities;
using BicycleRacing.Services.Models.Dtos;
using BicycleRacing.Services.Models.Requests;
using BicycleRacing.Services.Models.Results;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.WebUtilities;

namespace BicycleRacing.Services;

public class AccountService(
    UserManager<User> userManager,
    SignInManager<User> signInManager,
    IEmailSender emailSender)
{
    
    public async Task<SignupResult> SignupAsync(SignupRequest request, Func<string, string, string> buildConfirmationUrl)
    {
        var user = new User { UserName = request.Username, Email = request.Email };
        var result = await userManager.CreateAsync(user, request.Password);
        if (!result.Succeeded)
        {
            return new(false, false,
                result.Errors.Select(error => new AccountErrorDto(error.Code, error.Description)).ToArray());
        }

        var code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(
            await userManager.GenerateEmailConfirmationTokenAsync(user)));
        var callbackUrl = buildConfirmationUrl(user.Id, code);
        await emailSender.SendEmailAsync(request.Email, "Confirm your email",
            $"Confirm your account by <a href='{HtmlEncoder.Default.Encode(callbackUrl)}'>clicking here</a>.");

        var requiresConfirmation = userManager.Options.SignIn.RequireConfirmedAccount;
        if (!requiresConfirmation)
        {
            await signInManager.SignInAsync(user, isPersistent: false);
        }

        return new(true, requiresConfirmation, []);
    }

    public async Task<LoginOutcome> LoginAsync(LoginRequest request)
    {
        var user = await userManager.FindByEmailAsync(request.Email);
        if (user is null) return LoginOutcome.Failed;

        var result = await signInManager.PasswordSignInAsync(user, request.Password,
            request.RememberMe, lockoutOnFailure: true);
        if (result.Succeeded) return LoginOutcome.Succeeded;
        if (result.RequiresTwoFactor) return LoginOutcome.RequiresTwoFactor;
        if (result.IsLockedOut) return LoginOutcome.LockedOut;
        return LoginOutcome.Failed;
    }

    public async Task<IReadOnlyList<string>> ValidateSignupUsernameAsync(string username) =>
        await userManager.FindByNameAsync(username) is null ? [] : ["This username is already taken."];

    public async Task<IReadOnlyList<string>> ValidateSignupEmailAsync(string email) =>
        await userManager.FindByEmailAsync(email) is null ? [] : ["This email address is already taken."];

    public async Task<IReadOnlyList<string>> ValidateSignupPasswordAsync(string password)
    {
        var errors = new List<string>();
        foreach (var passwordValidator in userManager.PasswordValidators)
        {
            var result = await passwordValidator.ValidateAsync(userManager, new User(), password);
            errors.AddRange(result.Errors.Select(error => error.Description));
        }
        return errors;
    }
}
