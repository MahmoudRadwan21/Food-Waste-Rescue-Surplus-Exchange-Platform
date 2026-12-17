using System.Data;
using System.Security.Claims;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Provider;

public class ComplaintsModel : PageModel
{
    private readonly Database _db;
    public ComplaintsModel(Database db) => _db = db;

    [BindProperty] public string? Subject { get; set; }
    [BindProperty] public string? Description { get; set; }
    [BindProperty] public string? Target { get; set; }
    public List<SelectListItem> TargetOptions { get; private set; } = new();
    public List<ComplaintRow> Complaints { get; private set; } = new();
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public void OnGet() => Load();

    public string BadgeClass(string status) => status switch
    {
        "Open" => "warn",
        "Resolved" => "ok",
        "Dismissed" => "done",
        _ => ""
    };

    public IActionResult OnPost()
    {
        var subject = (Subject ?? "").Trim();
        var description = (Description ?? "").Trim();

        if (subject.Length < 3 || subject.Length > 150)
            ModelState.AddModelError(nameof(Subject), "Enter a subject between 3 and 150 characters.");
        if (description.Length < 10 || description.Length > 1000)
            ModelState.AddModelError(nameof(Description), "Enter details between 10 and 1000 characters.");

        var kind = "";
        var targetId = 0;
        var parts = (Target ?? "").Split(':');
        if (parts.Length == 2 && int.TryParse(parts[1], out var parsed) && parsed > 0)
        {
            kind = parts[0];
            targetId = parsed;
        }

        var existsSql = kind switch
        {
            "Listing" => "SELECT COUNT(*) FROM Food_Listing WHERE listing_id = @id AND provider_id = @me",
            "Collection" => @"SELECT COUNT(*) FROM Scheduled_Collection c
                JOIN Collection_Request r ON r.request_id = c.request_id
                JOIN Food_Listing l ON l.listing_id = r.listing_id
                WHERE c.collection_id = @id AND l.provider_id = @me",
            "User" => @"SELECT COUNT(*) FROM Recipient_Organization ro
                WHERE ro.user_id = @id AND EXISTS (
                    SELECT 1 FROM Collection_Request r
                    JOIN Food_Listing l ON l.listing_id = r.listing_id
                    WHERE r.recipient_id = ro.user_id AND l.provider_id = @me)",
            _ => ""
        };

        if (existsSql.Length == 0)
            ModelState.AddModelError(nameof(Target), "Choose what the complaint is about.");
        else if (_db.Scalar<int>(existsSql, new SqlParameter("@id", targetId), new SqlParameter("@me", UserId)) != 1)
            ModelState.AddModelError(nameof(Target), "That item was not found or is not related to your account.");

        if (!ModelState.IsValid)
        {
            Load();
            return Page();
        }

        int? listingId = kind == "Listing" ? targetId : null;
        int? collectionId = kind == "Collection" ? targetId : null;
        int? reportedUserId = kind == "User" ? targetId : null;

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
            new SqlParameter("@subject", subject),
            new SqlParameter("@description", description),
            new SqlParameter("@me", UserId),
            new SqlParameter("@listing", SqlDbType.Int) { Value = (object?)listingId ?? DBNull.Value },
            new SqlParameter("@collection", SqlDbType.Int) { Value = (object?)collectionId ?? DBNull.Value },
            new SqlParameter("@reported", SqlDbType.Int) { Value = (object?)reportedUserId ?? DBNull.Value });

        TempData["Success"] = "Your complaint was submitted to the administration team.";
        return RedirectToPage();
    }

    private void Load()
    {
        var options = new List<SelectListItem>();

        var pickups = new SelectListGroup { Name = "Pickups" };
        options.AddRange(_db.Query(@"SELECT TOP 100 c.collection_id, l.title, ro.organization_name, c.scheduled_time
            FROM Scheduled_Collection c
            JOIN Collection_Request r ON r.request_id = c.request_id
            JOIN Food_Listing l ON l.listing_id = r.listing_id
            JOIN Recipient_Organization ro ON ro.user_id = r.recipient_id
            WHERE l.provider_id = @me
            ORDER BY c.scheduled_time DESC",
            r => new SelectListItem
            {
                Value = "Collection:" + r.GetInt32(0),
                Text = $"{r.GetString(1)} \u00B7 {r.GetString(2)} \u00B7 {r.GetDateTime(3):d MMM yyyy}",
                Group = pickups
            },
            new SqlParameter("@me", UserId)));

        var listings = new SelectListGroup { Name = "My listings" };
        options.AddRange(_db.Query(@"SELECT TOP 100 listing_id, title, created_at
            FROM Food_Listing WHERE provider_id = @me ORDER BY created_at DESC",
            r => new SelectListItem
            {
                Value = "Listing:" + r.GetInt32(0),
                Text = r.IsDBNull(2) ? r.GetString(1) : $"{r.GetString(1)} \u00B7 listed {r.GetDateTime(2):d MMM yyyy}",
                Group = listings
            },
            new SqlParameter("@me", UserId)));

        var recipients = new SelectListGroup { Name = "Recipients you have dealt with" };
        options.AddRange(_db.Query(@"SELECT ro.user_id, ro.organization_name
            FROM Recipient_Organization ro
            WHERE EXISTS (
                SELECT 1 FROM Collection_Request r
                JOIN Food_Listing l ON l.listing_id = r.listing_id
                WHERE r.recipient_id = ro.user_id AND l.provider_id = @me)
            ORDER BY ro.organization_name",
            r => new SelectListItem
            {
                Value = "User:" + r.GetInt32(0),
                Text = r.GetString(1),
                Group = recipients
            },
            new SqlParameter("@me", UserId)));

        TargetOptions = options;

        Complaints = _db.Query(@"SELECT c.complaint_id, c.subject, c.complaint_status, c.complaint_date, c.resolution_note,
                CASE WHEN c.listing_id IS NOT NULL THEN N'Listing: ' + COALESCE(l.title, N'removed')
                     WHEN c.collection_id IS NOT NULL THEN N'Pickup: ' + COALESCE(pl.title, N'removed')
                     ELSE N'Recipient: ' + COALESCE(ro.organization_name, N'another user') END
            FROM User_Complaint c
            LEFT JOIN Food_Listing l ON l.listing_id = c.listing_id
            LEFT JOIN Scheduled_Collection sc ON sc.collection_id = c.collection_id
            LEFT JOIN Collection_Request cr ON cr.request_id = sc.request_id
            LEFT JOIN Food_Listing pl ON pl.listing_id = cr.listing_id
            LEFT JOIN Recipient_Organization ro ON ro.user_id = c.reported_user_id
            WHERE c.filed_by = @me
            ORDER BY c.complaint_date DESC",
            r => new ComplaintRow(r.GetInt32(0), r.GetString(1), r.GetString(5), r.GetString(2), r.GetDateTime(3),
                r.IsDBNull(4) ? null : r.GetString(4)),
            new SqlParameter("@me", UserId));
    }

    public record ComplaintRow(int Id, string Subject, string About, string Status, DateTime Date, string? Resolution);
}