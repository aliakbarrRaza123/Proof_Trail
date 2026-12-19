using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using ProofTrail.Models;
using ProofTrail.Services;
namespace ProofTrail.Areas.Identity.Pages.Account;
[AllowAnonymous]
[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("login")]
public class LoginModel(ProofTrail.Data.SqlDatabase db, SignInManager<ApplicationUser> signIn, UserManager<ApplicationUser> users, IAuditLogger audit) : PageModel
{
    [BindProperty] public InputModel Input { get; set; } = new();
    public string? ReturnUrl { get; set; }
    public class InputModel {
        [Required, EmailAddress,StringLength(256)] public string Email { get; set; } = "";
        [Required, StringLength(256), DataType(DataType.Password)] public string Password { get; set; } = "";
        [Display(Name="Remember me")] public bool RememberMe { get; set; }
    }
    public async Task<IActionResult> OnGetAsync(string? returnUrl = null) {
        ReturnUrl = returnUrl;
        if (User.Identity?.IsAuthenticated == true) return RedirectToAction("Dashboard", "Home", new { area = "" });
        return Page();
    }
    public async Task<IActionResult> OnPostAsync(string? returnUrl = null) {
        ReturnUrl = returnUrl;
        if (!ModelState.IsValid) {
            await audit.WriteAsync("LoginFailed","Authentication",outcome:"Failed");
            return Page();
        }
        await db.BeginAsync();
        try {
        var user = await users.FindByEmailAsync(Input.Email.Trim());
        var result = user is null ? Microsoft.AspNetCore.Identity.SignInResult.Failed : await signIn.PasswordSignInAsync(user, Input.Password, Input.RememberMe, lockoutOnFailure: true);
        await audit.WriteAsync(result.Succeeded ? "LoginSucceeded" : "LoginFailed","Authentication",
            actorEmail:Input.Email.Trim(),actorId:user?.Id,role:user==null?null:(await users.GetRolesAsync(user)).FirstOrDefault(),
            outcome:result.Succeeded?"Success":"Failed");
        await db.CommitAsync();
        if (result.Succeeded) {
            HttpContext.Session.Clear();
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)) return LocalRedirect(returnUrl);
            return RedirectToAction("Dashboard", "Home", new { area = "" });
        }
        ModelState.AddModelError("", result.IsLockedOut ? "Too many attempts. Try again after five minutes." : "Invalid email or password.");
        return Page();
        }
        catch { Response.Headers.Remove("Set-Cookie"); throw; }
        finally { await db.RollbackAsync(); }
    }
}
