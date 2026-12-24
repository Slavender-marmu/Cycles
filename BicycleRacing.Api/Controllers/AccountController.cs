using System.Text.Encodings.Web;
using BicycleRacing.Api.Models.InputModels;
using BicycleRacing.Api.Models.ViewModels;
using BicycleRacing.Services;
using BicycleRacing.Services.Models.Requests;
using BicycleRacing.Services.Models.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BicycleRacing.Api.Controllers;

[AllowAnonymous]
[AutoValidateAntiforgeryToken]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public class AccountController(AccountService accountService) : Controller
{
    [HttpGet("enter-account")]
    public IActionResult EnterAccount(string? returnUrl = null)
    {
        var destination = returnUrl ?? Url.Content("~/");
        if (User.Identity?.IsAuthenticated == true)
        {
            return LocalRedirect(destination);
        }

        return View(new EnterAccountViewModel { ReturnUrl = destination });
    }

    [HttpPost("enter-account")]
    public async Task<IActionResult> EnterAccount(string form, string? returnUrl = null)
    {
        var model = new EnterAccountViewModel { ReturnUrl = returnUrl ?? Url.Content("~/") };
        if (User.Identity?.IsAuthenticated == true)
        {
            return LocalRedirect(model.ReturnUrl);
        }

        switch (form)
        {
            case "signup":
                if (await TryUpdateModelAsync(model.Signup, nameof(model.Signup)))
                {
                    return await SignupAsync(model);
                }
                break;
            case "login":
                if (await TryUpdateModelAsync(model.Login, nameof(model.Login)))
                {
                    return await LoginAsync(model);
                }
                break;
            default:
                return BadRequest();
        }

        return form == "signup" && IsAjaxRequest ? SignupValidationErrors() : View(model);
    }

    [HttpPost("enter-account/validate-signup-field")]
    public async Task<IActionResult> ValidateSignupField(string field)
    {
        if (field is not ("Signup.Username" or "Signup.Email" or "Signup.Password" or "Signup.ConfirmPassword"))
        {
            return BadRequest();
        }

        var input = new SignupInputModel();
        await TryUpdateModelAsync(input, "Signup");
        var errors = ModelState[field]?.Errors.Select(error => error.ErrorMessage).ToList() ?? [];
        if (errors.Count == 0)
        {
            errors.AddRange(field switch
            {
                "Signup.Username" => await accountService.ValidateSignupUsernameAsync(input.Username),
                "Signup.Email" => await accountService.ValidateSignupEmailAsync(input.Email),
                "Signup.Password" => await accountService.ValidateSignupPasswordAsync(input.Password),
                _ => []
            });
        }

        return Json(errors.Count == 0 ? (object)true : HtmlEncoder.Default.Encode(string.Join(" ", errors)));
    }

    private async Task<IActionResult> SignupAsync(EnterAccountViewModel model)
    {
        var result = await accountService.SignupAsync(new SignupRequest
        {
            Username = model.Signup.Username,
            Email = model.Signup.Email,
            Password = model.Signup.Password
        }, (userId, code) => Url.Page("/Account/ConfirmEmail", pageHandler: null,
            values: new { area = "Identity", userId, code, returnUrl = model.ReturnUrl },
            protocol: Request.Scheme)!);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                var field = error.Code switch
                {
                    "DuplicateUserName" or "InvalidUserName" => "Signup.Username",
                    "DuplicateEmail" or "InvalidEmail" => "Signup.Email",
                    _ when error.Code.StartsWith("Password", StringComparison.Ordinal) => "Signup.Password",
                    _ => nameof(model.Signup)
                };
                ModelState.AddModelError(field, error.Description);
            }
            return IsAjaxRequest ? SignupValidationErrors() : View(nameof(EnterAccount), model);
        }

        if (result.RequiresConfirmation)
        {
            if (IsAjaxRequest)
            {
                return Json(new
                {
                    redirectUrl = Url.Page("/Account/RegisterConfirmation",
                        new { area = "Identity", email = model.Signup.Email, returnUrl = model.ReturnUrl })
                });
            }
            return RedirectToPage("/Account/RegisterConfirmation",
                new { area = "Identity", email = model.Signup.Email, returnUrl = model.ReturnUrl });
        }

        if (IsAjaxRequest)
        {
            if (!Url.IsLocalUrl(model.ReturnUrl))
            {
                throw new InvalidOperationException("The return URL must be local.");
            }
            return Json(new { redirectUrl = Url.Content(model.ReturnUrl!) });
        }
        return LocalRedirect(model.ReturnUrl!);
    }

    private async Task<IActionResult> LoginAsync(EnterAccountViewModel model)
    {
        var result = await accountService.LoginAsync(new LoginRequest
        {
            Email = model.Login.Email,
            Password = model.Login.Password,
            RememberMe = model.Login.RememberMe
        });
        if (result == LoginOutcome.Succeeded)
            return LocalRedirect(model.ReturnUrl!);

        if (result == LoginOutcome.RequiresTwoFactor)
            return RedirectToPage("/Account/LoginWith2fa",
                new { area = "Identity", returnUrl = model.ReturnUrl, rememberMe = model.Login.RememberMe });

        if (result == LoginOutcome.LockedOut)
            ModelState.AddModelError(nameof(model.Login),
                "This account is temporarily locked. Please try again later.");
        else
            ModelState.AddModelError(nameof(model.Login),
                "Unable to log in. Check your email and password, and make sure your email is confirmed.");

        return View(nameof(EnterAccount), model);
    }

    private bool IsAjaxRequest => Request.Headers["X-Requested-With"] == "XMLHttpRequest";

    private IActionResult SignupValidationErrors() => UnprocessableEntity(new
    {
        errors = ModelState.Where(entry => entry.Value!.Errors.Count > 0)
            .ToDictionary(entry => entry.Key, entry => entry.Value!.Errors
                .Select(error => error.ErrorMessage).ToArray())
    });
}
