
using System.Security.Claims;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Admin.Approvals;

[Authorize(Policy = "AdminOnly")]
public class IndexModel : PageModel
{
    private readonly Database _db;

    public IndexModel(Database db)
    {
        _db = db;
    }

    public List<PendingAccount> Accounts { get; private set; } = new();

    public void OnGet()
    {
        LoadAccounts();
    }

    public IActionResult OnPostApprove(int userId)
    {
        return Decide(userId, "Approved", "Active");
    }

    public IActionResult OnPostReject(int userId)
    {
        return Decide(userId, "Rejected", "Rejected");
    }

    private IActionResult Decide(int userId, string decision, string accountStatus)
    {
        var adminId = int.Parse(
            User.FindFirstValue(ClaimTypes.NameIdentifier)!
        );

        var rows = _db.Execute(@"
UPDATE User_Account
SET account_status = @status,
    decision = @decision,
    decision_date = SYSDATETIME(),
    approved_by = @admin
WHERE user_id = @id
  AND account_status = 'Pending'
  AND EXISTS (
      SELECT 1 FROM Food_Provider WHERE user_id = @id
      UNION ALL
      SELECT 1 FROM Recipient_Organization WHERE user_id = @id
  )",
            new SqlParameter("@status", accountStatus),
            new SqlParameter("@decision", decision),
            new SqlParameter("@admin", adminId),
            new SqlParameter("@id", userId));

        if (rows > 0)
        {
            var name = _db.Query(@"
SELECT COALESCE(p.business_name, o.organization_name, u.username)
FROM User_Account u
LEFT JOIN Food_Provider p ON p.user_id = u.user_id
LEFT JOIN Recipient_Organization o ON o.user_id = u.user_id
WHERE u.user_id = @id",
                r => r.GetString(0),
                new SqlParameter("@id", userId)).First();

            if (decision == "Approved")
            {
                _db.Execute(@"
INSERT INTO User_Notification (notification_type, message, user_id)
VALUES ('Account Approved', @message, @id)",
                    new SqlParameter("@message", "Your account was approved. You can now use the platform."),
                    new SqlParameter("@id", userId));
            }

            TempData["Success"] = $"{name} was {decision.ToLower()}.";
        }
        else
        {
            TempData["Error"] = "Account was not found or is no longer pending.";
        }

        return RedirectToPage();
    }

    private void LoadAccounts()
    {
        Accounts = _db.Query(@"
SELECT
    u.user_id,
    u.username,
    u.email,
    u.phone,
    u.created_at,
    CASE
        WHEN p.user_id IS NOT NULL THEN 'Food Provider'
        WHEN o.user_id IS NOT NULL THEN 'Recipient Organization'
        ELSE 'Unknown'
    END AS account_type,
    COALESCE(p.business_name, o.organization_name, u.username) AS display_name,
    COALESCE(p.business_type, o.organization_type, '') AS category
FROM User_Account u
LEFT JOIN Food_Provider p ON p.user_id = u.user_id
LEFT JOIN Recipient_Organization o ON o.user_id = u.user_id
WHERE u.account_status = 'Pending'
  AND (p.user_id IS NOT NULL OR o.user_id IS NOT NULL)
ORDER BY u.created_at ASC",
            r => new PendingAccount(
                r.GetInt32(0),
                r.GetString(1),
                r.GetString(2),
                r.IsDBNull(3) ? null : r.GetString(3),
                r.GetDateTime(4),
                r.GetString(5),
                r.GetString(6),
                r.GetString(7)
            ));
    }

    public record PendingAccount(
        int UserId,
        string Username,
        string Email,
        string? Phone,
        DateTime CreatedAt,
        string AccountType,
        string DisplayName,
        string Category
    );
}
