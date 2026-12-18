using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FoodWasteRescue.Web.Pages.Admin;

public class IndexModel : PageModel
{
    private readonly Database _db;
    public IndexModel(Database db) => _db = db;

    public int OpenComplaints { get; private set; }
    public int TotalComplaints { get; private set; }
    public int PendingApprovals { get; private set; }
    public int ActiveListings { get; private set; }
    public int PendingRequests { get; private set; }
    public int CompletedCollections { get; private set; }
    public int UnreadNotifications { get; private set; }
    public List<ComplaintRow> RecentComplaints { get; private set; } = new();

    public void OnGet()
    {
        var stats = _db.Query(@"
SELECT
 (SELECT COUNT(*) FROM User_Complaint WHERE complaint_status IN ('Open','Under Review')),
 (SELECT COUNT(*) FROM User_Complaint),
 (SELECT COUNT(*) FROM User_Account WHERE account_status = 'Pending'),
 (SELECT COUNT(*) FROM Food_Listing WHERE listing_status = 'Available' AND expiry_date > SYSDATETIME()),
 (SELECT COUNT(*) FROM Collection_Request WHERE request_status = 'Pending'),
 (SELECT COUNT(*) FROM Scheduled_Collection WHERE collection_status = 'Completed'),
 (SELECT COUNT(*) FROM User_Notification WHERE user_id = @admin AND is_read = 0)",
            r => new int[] { r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3), r.GetInt32(4), r.GetInt32(5), r.GetInt32(6) },
            new Microsoft.Data.SqlClient.SqlParameter("@admin", int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value))).First();
        OpenComplaints = stats[0]; TotalComplaints = stats[1]; PendingApprovals = stats[2];
        ActiveListings = stats[3]; PendingRequests = stats[4]; CompletedCollections = stats[5];
        UnreadNotifications = stats[6];

        RecentComplaints = _db.Query(@"
SELECT TOP 5 c.complaint_id, c.subject, c.complaint_status, c.complaint_date,
       COALESCE(a.full_name, p.business_name, o.organization_name, u.username)
FROM User_Complaint c
JOIN User_Account u ON u.user_id = c.filed_by
LEFT JOIN Administrator a ON a.user_id = u.user_id
LEFT JOIN Food_Provider p ON p.user_id = u.user_id
LEFT JOIN Recipient_Organization o ON o.user_id = u.user_id
ORDER BY c.complaint_date DESC",
            r => new ComplaintRow(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetDateTime(3), r.GetString(4)));
    }

    public record ComplaintRow(int Id, string Subject, string Status, DateTime Date, string FiledBy);
}
