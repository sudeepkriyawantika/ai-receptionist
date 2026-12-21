using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Receptionist.Portal.Pages.Account;

public sealed class ResetPasswordModel : PageModel
{
    private readonly UserManager<IdentityUser> _users;

    public ResetPasswordModel(UserManager<IdentityUser> users) => _users = users;

    [BindProperty, Required, EmailAddress]
    public string Email { get; set; } = "";

    [BindProperty, Required]
    public string Token { get; set; } = "";

    [BindProperty, Required, DataType(DataType.Password), MinLength(8)]
    public string NewPassword { get; set; } = "";

    [BindProperty, Required, DataType(DataType.Password), Compare(nameof(NewPassword))]
    public string ConfirmPassword { get; set; } = "";

    public bool Succeeded { get; private set; }
    public string? ErrorMessage { get; private set; }

    public void OnGet(string? email, string? token)
    {
        Email = email ?? "";
        Token = token ?? "";
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid)
        {
            ErrorMessage = "Please check the fields below (passwords must match and be at least 8 characters).";
            return Page();
        }

        var user = await _users.FindByEmailAsync(Email.Trim());
        if (user is null)
        {
            Succeeded = true;
            return Page();
        }

        var result = await _users.ResetPasswordAsync(user, Token, NewPassword);
        if (!result.Succeeded)
        {
            ErrorMessage = string.Join(" ", result.Errors.Select(e => e.Description));
            return Page();
        }

        Succeeded = true;
        return Page();
    }
}
