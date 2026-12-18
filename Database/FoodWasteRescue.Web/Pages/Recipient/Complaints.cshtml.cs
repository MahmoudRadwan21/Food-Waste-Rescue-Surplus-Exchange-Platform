using System.Security.Claims;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;
using System.Data;

namespace FoodWasteRescue.Web.Pages.Recipient;

public class ComplaintsModel : PageModel
{
    private readonly Database _db;
    public ComplaintsModel(Database db) => _db = db;

    [BindProperty] public string Subject { get; set; } = "";
    [BindProperty] public string Description { get; set; } = "";
    [BindProperty] public string TargetType { get; set; } = "Listing";
    [BindProperty] public int? TargetId { get; set; }
    public List<ComplaintRow> Complaints { get; private set; } = new();
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public void OnGet() => Load();

    public IActionResult OnPost()
    {
        Subject = Subject.Trim();
        Description = Description.Trim();
        if (Subject.Length < 3 || Subject.Length > 150 || Description.Length < 10 || Description.Length > 1000)
        {
            ModelState.AddModelError(string.Empty, "Enter a subject (3–150 characters) and details (10–1000 characters).");
            Load();
            return Page();
        }
        if (TargetId is null || TargetId <= 0)
        {
            ModelState.AddModelError(nameof(TargetId), "Enter a valid target ID.");
            Load();
            return Page();
        }

        int? listingId = null, collectionId = null, reportedUserId = null;
        string existsSql;
        switch (TargetType)
        {
            case "Listing":
                listingId = TargetId;
                existsSql = "SELECT COUNT(*) FROM Food_Listing WHERE listing_id=@target";
                break;
            case "Collection":
                collectionId = TargetId;
                existsSql = @"SELECT COUNT(*) FROM Scheduled_Collection c
                    JOIN Collection_Request r ON r.request_id=c.request_id
                    JOIN Food_Listing l ON l.listing_id=r.listing_id
                    WHERE c.collection_id=@target AND (r.recipient_id=@me OR l.provider_id=@me)";
                break;
            case "User":
                reportedUserId = TargetId;
                if (reportedUserId == UserId)
                {
                    ModelState.AddModelError(nameof(TargetId), "You cannot report your own account.");
                    Load(); return Page();
                }
                existsSql = "SELECT COUNT(*) FROM User_Account WHERE user_id=@target";
                break;
            default:
                ModelState.AddModelError(nameof(TargetType), "Choose a valid complaint target.");
                Load(); return Page();
        }

        var valid = TargetType == "Collection"
            ? _db.Scalar<int>(existsSql, new SqlParameter("@target", TargetId.Value), new SqlParameter("@me", UserId))
            : _db.Scalar<int>(existsSql, new SqlParameter("@target", TargetId.Value));
        if (valid != 1)
        {
            ModelState.AddModelError(nameof(TargetId), "The selected target was not found or is not related to your account.");
            Load(); return Page();
        }

        const string insertSql = @"
SET NOCOUNT ON; SET XACT_ABORT ON;
BEGIN TRANSACTION;
INSERT INTO User_Complaint(subject, description, filed_by, listing_id, collection_id, reported_user_id)
VALUES(@subject, @description, @me, @listing, @collection, @reported);
DECLARE @complaintId INT = SCOPE_IDENTITY();
INSERT INTO User_Notification(notification_type, message, user_id)
SELECT 'Complaint Update', N'A new complaint #' + CAST(@complaintId AS NVARCHAR(20)) + N' was submitted and needs review.', a.user_id
FROM Administrator a;
COMMIT;
SELECT @complaintId;";
        _db.Scalar<int>(insertSql,
            new SqlParameter("@subject", Subject),
            new SqlParameter("@description", Description),
            new SqlParameter("@me", UserId),
            new SqlParameter("@listing", SqlDbType.Int) { Value = (object?)listingId ?? DBNull.Value },
            new SqlParameter("@collection", SqlDbType.Int) { Value = (object?)collectionId ?? DBNull.Value },
            new SqlParameter("@reported", SqlDbType.Int) { Value = (object?)reportedUserId ?? DBNull.Value });

        TempData["Success"] = "Your complaint was submitted to the administration team.";
        return RedirectToPage();
    }

    private void Load()
    {
        Complaints = _db.Query(@"SELECT complaint_id, subject, complaint_status, complaint_date, resolution_note
            FROM User_Complaint WHERE filed_by=@me ORDER BY complaint_date DESC",
            r => new ComplaintRow(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetDateTime(3),
                r.IsDBNull(4) ? null : r.GetString(4)),
            new SqlParameter("@me", UserId));
    }

    public record ComplaintRow(int Id, string Subject, string Status, DateTime Date, string? Resolution);
}
