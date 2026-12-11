using System.Security.Claims;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Admin.Complaints;

public class IndexModel : PageModel
{
    private readonly Database _db;
    public IndexModel(Database db) => _db = db;
    public List<ComplaintRow> Complaints { get; private set; } = new();

    public void OnGet() => Load();

    public IActionResult OnPostUpdate(int complaintId, string status, string? resolutionNote)
    {
        var allowed = new[] { "Open", "Under Review", "Resolved", "Dismissed" };
        if (!allowed.Contains(status))
        {
            TempData["Error"] = "Invalid complaint status.";
            return RedirectToPage();
        }
        var adminId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var rows = _db.Execute(@"
UPDATE User_Complaint
SET complaint_status=@status,
    resolution_note=@note,
    resolved_by=CASE WHEN @status IN ('Resolved','Dismissed') THEN @admin ELSE NULL END,
    resolved_date=CASE WHEN @status IN ('Resolved','Dismissed') THEN SYSDATETIME() ELSE NULL END
WHERE complaint_id=@id",
            new SqlParameter("@status", status),
            new SqlParameter("@note", (object?)resolutionNote?.Trim() ?? DBNull.Value),
            new SqlParameter("@admin", adminId),
            new SqlParameter("@id", complaintId));
        if (rows > 0)
        {
            _db.Execute(@"INSERT INTO User_Notification(notification_type,message,user_id)
                SELECT 'Complaint Update', @message, filed_by FROM User_Complaint WHERE complaint_id=@id",
                new SqlParameter("@message", "Your complaint #" + complaintId + " status was updated to " + status + "."),
                new SqlParameter("@id", complaintId));
            TempData["Success"] = "Complaint updated and the user was notified.";
        }
        else TempData["Error"] = "Complaint was not found.";
        return RedirectToPage();
    }

    private void Load()
    {
        Complaints = _db.Query(@"
SELECT c.complaint_id, c.subject, c.description, c.complaint_status, c.complaint_date,
       COALESCE(a.full_name,p.business_name,o.organization_name,u.username),
       c.listing_id,c.collection_id,c.reported_user_id,c.resolution_note
FROM User_Complaint c
JOIN User_Account u ON u.user_id=c.filed_by
LEFT JOIN Administrator a ON a.user_id=u.user_id
LEFT JOIN Food_Provider p ON p.user_id=u.user_id
LEFT JOIN Recipient_Organization o ON o.user_id=u.user_id
ORDER BY CASE WHEN c.complaint_status IN ('Open','Under Review') THEN 0 ELSE 1 END, c.complaint_date DESC",
            r => new ComplaintRow(r.GetInt32(0),r.GetString(1),r.GetString(2),r.GetString(3),r.GetDateTime(4),r.GetString(5),
                r.IsDBNull(6)?null:r.GetInt32(6),r.IsDBNull(7)?null:r.GetInt32(7),r.IsDBNull(8)?null:r.GetInt32(8),
                r.IsDBNull(9)?null:r.GetString(9)));
    }

    public record ComplaintRow(int Id,string Subject,string Description,string Status,DateTime Date,string FiledBy,
        int? ListingId,int? CollectionId,int? ReportedUserId,string? ResolutionNote)
    {
        public string Target => ListingId is not null ? "Listing #" + ListingId :
            CollectionId is not null ? "Collection #" + CollectionId : "User #" + ReportedUserId;
    }
}
