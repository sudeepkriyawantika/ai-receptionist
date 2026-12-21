using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Receptionist.Portal.Pages.Account;

public sealed class LogoutModel : PageModel
{
    private readonly SignInManager<IdentityUser> _signInManager;
    public LogoutModel(SignInManager<IdentityUser> signInManager) => _signInManager = signInManager;

    public async Task<IActionResult> OnPostAsync()
    {
        await _signInManager.SignOutAsync();
        return RedirectToPage("/Account/Login");
    }
}
