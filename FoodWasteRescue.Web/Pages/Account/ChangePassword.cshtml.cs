using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Account;

[Authorize]
public class ChangePasswordModel : PageModel
{
    private readonly Database _db;

    public ChangePasswordModel(Database db)
    {
        _db = db;
    }

    [BindProperty]
    [Required(ErrorMessage = "Enter your current password.")]
    public string CurrentPassword { get; set; } = "";

    [BindProperty]
    [Required(ErrorMessage = "Choose a new password.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Password must be at least 8 characters.")]
    [RegularExpression(@"^(?=.*[A-Za-z])(?=.*\d).+$", ErrorMessage = "Password must contain a letter and a number.")]
    public string NewPassword { get; set; } = "";

    [BindProperty]
    [Required(ErrorMessage = "Repeat the new password.")]
    [Compare(nameof(NewPassword), ErrorMessage = "Passwords do not match.")]
    public string ConfirmPassword { get; set; } = "";

    public void OnGet()
    {
    }

    public IActionResult OnPost()
    {
        if (!ModelState.IsValid)
            return Page();

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        var currentHash = _db.Query(
            "SELECT password_hash FROM User_Account WHERE user_id = @id",
            r => r.GetString(0),
            new SqlParameter("@id", userId)).FirstOrDefault();

        if (currentHash is null || !PasswordHasher.Verify(CurrentPassword, currentHash))
        {
            ModelState.AddModelError(nameof(CurrentPassword), "Current password is incorrect.");
            return Page();
        }

        if (CurrentPassword == NewPassword)
        {
            ModelState.AddModelError(nameof(NewPassword), "The new password must be different from the current one.");
            return Page();
        }

        _db.Execute(
            "UPDATE User_Account SET password_hash = @hash WHERE user_id = @id",
            new SqlParameter("@hash", PasswordHasher.Hash(NewPassword)),
            new SqlParameter("@id", userId));

        TempData["Success"] = "Your password was changed.";
        return LocalRedirect("/");
    }
}