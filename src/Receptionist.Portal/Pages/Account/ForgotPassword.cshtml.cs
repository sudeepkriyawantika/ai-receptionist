using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Receptionist.Portal.Pages.Account;

public sealed class ForgotPasswordModel : PageModel
{
    private readonly UserManager<IdentityUser> _users;

    public ForgotPasswordModel(UserManager<IdentityUser> users) => _users = users;

    [BindProperty, Required, EmailAddress]
    public string Email { get; set; } = "";

    public bool Submitted { get; private set; }
    public string? ResetLink { get; private set; }

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid) return Page();

        Submitted = true;
        var user = await _users.FindByEmailAsync(Email.Trim());
        if (user is null) return Page();

        var token = await _users.GeneratePasswordResetTokenAsync(user);
        // Until outbound email is configured for system auth messages, surface the link in Development only.
        if (HttpContext.RequestServices.GetRequiredService<IWebHostEnvironment>().IsDevelopment())
        {
            ResetLink = Url.Page("/Account/ResetPassword", null, new { email = user.Email, token }, Request.Scheme);
        }

        return Page();
    }
}
