using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Admin.Admins;

[Authorize(Policy = "AdminOnly")]
[BindProperties]
public class CreateModel : PageModel
{
    private readonly Database _db;

    public CreateModel(Database db)
    {
        _db = db;
    }

    [Required(ErrorMessage = "Enter the full name.")]
    [StringLength(100)]
    public string FullName { get; set; } = "";

    [Required(ErrorMessage = "Choose a username.")]
    [RegularExpression(@"^[A-Za-z0-9_.]{3,50}$", ErrorMessage = "Use 3 to 50 letters, numbers, dots or underscores.")]
    public string Username { get; set; } = "";

    [Required(ErrorMessage = "Enter the email.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(120)]
    public string Email { get; set; } = "";

    [RegularExpression(@"^\+?[0-9\s\-]{7,20}$", ErrorMessage = "Enter a valid phone number.")]
    public string? Phone { get; set; }

    [Required(ErrorMessage = "Choose a temporary password.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Password must be at least 8 characters.")]
    [RegularExpression(@"^(?=.*[A-Za-z])(?=.*\d).+$", ErrorMessage = "Password must contain a letter and a number.")]
    public string Password { get; set; } = "";

    [Required(ErrorMessage = "Repeat the password.")]
    [Compare(nameof(Password), ErrorMessage = "Passwords do not match.")]
    public string ConfirmPassword { get; set; } = "";

    public void OnGet()
    {
    }

    public IActionResult OnPost()
    {
        if (ModelState.IsValid)
        {
            if (_db.Scalar<int>("SELECT COUNT(*) FROM User_Account WHERE username = @v", new SqlParameter("@v", Username.Trim())) > 0)
                ModelState.AddModelError(nameof(Username), "This username is already taken.");

            if (_db.Scalar<int>("SELECT COUNT(*) FROM User_Account WHERE email = @v", new SqlParameter("@v", Email.Trim())) > 0)
                ModelState.AddModelError(nameof(Email), "This email is already registered.");
        }

        if (!ModelState.IsValid)
            return Page();

        var creatorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var phone = string.IsNullOrWhiteSpace(Phone) ? (object)DBNull.Value : Phone.Trim();

        const string sql = @"
SET XACT_ABORT ON;
BEGIN TRANSACTION;
INSERT INTO User_Account (username, email, password_hash, account_status, phone, decision, decision_date, approved_by)
VALUES (@username, @email, @hash, 'Active', @phone, 'Approved', SYSDATETIME(), @creator);
INSERT INTO Administrator (user_id, full_name, created_by)
VALUES (SCOPE_IDENTITY(), @fullName, @creator);
COMMIT;";

        _db.Execute(sql,
            new SqlParameter("@username", Username.Trim()),
            new SqlParameter("@email", Email.Trim()),
            new SqlParameter("@hash", PasswordHasher.Hash(Password)),
            new SqlParameter("@phone", phone),
            new SqlParameter("@fullName", FullName.Trim()),
            new SqlParameter("@creator", creatorId));

        TempData["Success"] = $"Administrator '{Username.Trim()}' was created.";
        return RedirectToPage();
    }
}