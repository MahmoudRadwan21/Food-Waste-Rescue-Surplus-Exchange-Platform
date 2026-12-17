
using System.Security.Claims;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Admin.Users;

[Authorize(Policy = "AdminOnly")]
public class IndexModel : PageModel
{
    private readonly Database _db;

    public IndexModel(Database db)
    {
        _db = db;
    }

    public List<UserRow> Users { get; private set; } = new();

    public void OnGet()
    {
        LoadUsers();
    }

    public IActionResult OnPostSuspend(int userId)
    {
        return ChangeStatus(userId, "Suspended", "Active");
    }

    public IActionResult OnPostActivate(int userId)
    {
        return ChangeStatus(userId, "Active", "Suspended");
    }

    private IActionResult ChangeStatus(int userId, string newStatus, string currentStatus)
    {
        var adminId = int.Parse(
            User.FindFirstValue(ClaimTypes.NameIdentifier)!
        );

        if (userId == adminId)
        {
            TempData["Error"] = "You cannot change your own account status.";
            return RedirectToPage();
        }

        var rows = _db.Execute(@"
UPDATE User_Account
SET account_status = @newStatus
WHERE user_id = @id
  AND account_status = @currentStatus
  AND (
      EXISTS (SELECT 1 FROM Food_Provider WHERE user_id = @id)
      OR EXISTS (SELECT 1 FROM Recipient_Organization WHERE user_id = @id)
  )",
            new SqlParameter("@newStatus", newStatus),
            new SqlParameter("@id", userId),
            new SqlParameter("@currentStatus", currentStatus));

        if (rows > 0)
        {
            TempData["Success"] = $"User #{userId} status changed to {newStatus}.";
        }
        else
        {
            TempData["Error"] = "User was not found or its status cannot be changed.";
        }

        return RedirectToPage();
    }

    private void LoadUsers()
    {
        Users = _db.Query(@"
SELECT
    u.user_id,
    u.username,
    u.email,
    u.phone,
    u.account_status,
    u.created_at,
    CASE
        WHEN a.user_id IS NOT NULL THEN 'Administrator'
        WHEN p.user_id IS NOT NULL THEN 'Food Provider'
        WHEN o.user_id IS NOT NULL THEN 'Recipient Organization'
        ELSE 'Unknown'
    END AS role_name,
    COALESCE(a.full_name, p.business_name, o.organization_name, u.username)
        AS display_name
FROM User_Account u
LEFT JOIN Administrator a ON a.user_id = u.user_id
LEFT JOIN Food_Provider p ON p.user_id = u.user_id
LEFT JOIN Recipient_Organization o ON o.user_id = u.user_id
ORDER BY u.created_at DESC",
            r => new UserRow(
                r.GetInt32(0),
                r.GetString(1),
                r.GetString(2),
                r.IsDBNull(3) ? null : r.GetString(3),
                r.GetString(4),
                r.GetDateTime(5),
                r.GetString(6),
                r.GetString(7)
            ));
    }

    public record UserRow(
        int Id,
        string Username,
        string Email,
        string? Phone,
        string Status,
        DateTime CreatedAt,
        string Role,
        string DisplayName
    );
}
