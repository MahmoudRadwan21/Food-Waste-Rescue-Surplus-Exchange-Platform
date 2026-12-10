using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Account;

[Authorize]
public class ProfileModel : PageModel
{
    private readonly Database _db;

    public ProfileModel(Database db)
    {
        _db = db;
    }

    public string Username { get; private set; } = "";
    public string DisplayName { get; private set; } = "";
    public string Status { get; private set; } = "";
    public string Role { get; private set; } = "";
    public DateTime CreatedAt { get; private set; }

    [BindProperty]
    [Required(ErrorMessage = "Enter your email.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(120)]
    public string Email { get; set; } = "";

    [BindProperty]
    [RegularExpression(@"^\+?[0-9\s\-]{7,20}$", ErrorMessage = "Enter a valid phone number.")]
    public string? Phone { get; set; }

    public IActionResult OnGet()
    {
        return LoadDetails(fillForm: true) ? Page() : LocalRedirect("/");
    }

    public IActionResult OnPost()
    {
        var userId = CurrentUserId();

        if (ModelState.IsValid
            && _db.Scalar<int>(
                "SELECT COUNT(*) FROM User_Account WHERE email = @email AND user_id <> @id",
                new SqlParameter("@email", Email.Trim()),
                new SqlParameter("@id", userId)) > 0)
        {
            ModelState.AddModelError(nameof(Email), "This email is already used by another account.");
        }

        if (!ModelState.IsValid)
        {
            return LoadDetails(fillForm: false) ? Page() : LocalRedirect("/");
        }

        var phone = string.IsNullOrWhiteSpace(Phone) ? (object)DBNull.Value : Phone.Trim();

        _db.Execute(
            "UPDATE User_Account SET email = @email, phone = @phone WHERE user_id = @id",
            new SqlParameter("@email", Email.Trim()),
            new SqlParameter("@phone", phone),
            new SqlParameter("@id", userId));

        TempData["Success"] = "Your profile was updated.";
        return RedirectToPage();
    }

    private int CurrentUserId()
    {
        return int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    }

    private bool LoadDetails(bool fillForm)
    {
        const string sql = @"
SELECT u.username, u.email, u.phone, u.account_status, u.created_at,
       COALESCE(a.full_name, p.business_name, r.organization_name) AS display_name
FROM User_Account u
LEFT JOIN Administrator a ON a.user_id = u.user_id
LEFT JOIN Food_Provider p ON p.user_id = u.user_id
LEFT JOIN Recipient_Organization r ON r.user_id = u.user_id
WHERE u.user_id = @id";

        var row = _db.Query(
            sql,
            r => new ProfileRow(
                r.GetString(0),
                r.GetString(1),
                r.IsDBNull(2) ? null : r.GetString(2),
                r.GetString(3),
                r.GetDateTime(4),
                r.IsDBNull(5) ? "" : r.GetString(5)),
            new SqlParameter("@id", CurrentUserId())).FirstOrDefault();

        if (row is null)
            return false;

        Username = row.Username;
        Status = row.Status;
        CreatedAt = row.CreatedAt;
        DisplayName = row.DisplayName;
        Role = User.FindFirstValue(ClaimTypes.Role) ?? "";

        if (fillForm)
        {
            Email = row.Email;
            Phone = row.Phone;
        }

        return true;
    }

    private record ProfileRow(string Username, string Email, string? Phone, string Status, DateTime CreatedAt, string DisplayName);
}