using System.Data;
using System.Security.Claims;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Admin.Complaints;

public class IndexModel : PageModel
{
    private readonly Database _db;
    public static readonly string[] AllowedStatuses = { "Open", "Under Review", "Resolved", "Dismissed" };

    public IndexModel(Database db) => _db = db;

    [BindProperty(SupportsGet = true)]
    public string? Filter { get; set; }

    [BindProperty(SupportsGet = true, Name = "q")]
    public string? Q { get; set; }

    public string Query => AdminUi.CleanQuery(Q);
    public List<ComplaintRow> Complaints { get; private set; } = new();
    public Dictionary<string, int> Counts { get; private set; } = new(StringComparer.OrdinalIgnoreCase);
    public int TotalCount { get; private set; }
    public string ActiveFilter => AllowedStatuses.Contains(Filter) ? Filter! : "All";

    public void OnGet() => Load();

    public IActionResult OnGetSuggest(string? q)
    {
        var term = AdminUi.CleanQuery(q);
        if (term.Length == 0) return new JsonResult(Array.Empty<string>());
        var like = new SqlParameter("@q", SqlDbType.NVarChar, 120) { Value = AdminUi.EscapeLike(term) + "%" };
        const string sql = @"
SELECT TOP 8 s FROM (
    SELECT c.subject AS s FROM User_Complaint c WHERE c.subject LIKE @q ESCAPE '\'
    UNION
    SELECT COALESCE(a.full_name, p.business_name, o.organization_name, u.username)
    FROM User_Complaint c
    JOIN User_Account u ON u.user_id = c.filed_by
    LEFT JOIN Administrator a ON a.user_id = u.user_id
    LEFT JOIN Food_Provider p ON p.user_id = u.user_id
    LEFT JOIN Recipient_Organization o ON o.user_id = u.user_id
    WHERE COALESCE(a.full_name, p.business_name, o.organization_name, u.username) LIKE @q ESCAPE '\'
) x ORDER BY s";
        return new JsonResult(_db.Query(sql, r => r.GetString(0), like));
    }

    public IActionResult OnPostUpdate(int complaintId, string status, string? resolutionNote, string? returnFilter)
    {
        if (!AllowedStatuses.Contains(status))
        {
            TempData["Error"] = "Invalid complaint status.";
            return RedirectToPage(new { filter = AllowedStatuses.Contains(returnFilter) ? returnFilter : null, q = string.IsNullOrEmpty(Query) ? null : Query });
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
            new SqlParameter("@note", string.IsNullOrWhiteSpace(resolutionNote) ? (object)DBNull.Value : resolutionNote.Trim()),
            new SqlParameter("@admin", adminId),
            new SqlParameter("@id", complaintId));

        if (rows > 0)
        {
            _db.Execute(@"INSERT INTO User_Notification(notification_type,message,user_id)
                SELECT 'Complaint Update', @message, filed_by FROM User_Complaint WHERE complaint_id=@id",
                new SqlParameter("@message", "Your complaint #" + complaintId + " status was updated to " + status + "."),
                new SqlParameter("@id", complaintId));
            TempData["Success"] = "Complaint #" + complaintId + " updated and the user was notified.";
        }
        else
        {
            TempData["Error"] = "Complaint was not found.";
        }

        return RedirectToPage(new { filter = AllowedStatuses.Contains(returnFilter) ? returnFilter : null, q = string.IsNullOrEmpty(Query) ? null : Query });
    }

    private void Load()
    {
        var all = _db.Query(@"
SELECT c.complaint_id, c.subject, c.description, c.complaint_status, c.complaint_date,
       COALESCE(a.full_name,p.business_name,o.organization_name,u.username),
       COALESCE(
         (SELECT 'Listing: ' + fl.title FROM Food_Listing fl WHERE fl.listing_id = c.listing_id),
         (SELECT 'Pickup of ' + fl2.title
            FROM Scheduled_Collection sc
            JOIN Collection_Request cr ON cr.request_id = sc.request_id
            JOIN Food_Listing fl2 ON fl2.listing_id = cr.listing_id
           WHERE sc.collection_id = c.collection_id),
         (SELECT 'Account: ' + COALESCE(p2.business_name, o2.organization_name, a2.full_name, u2.username)
            FROM User_Account u2
            LEFT JOIN Administrator a2 ON a2.user_id = u2.user_id
            LEFT JOIN Food_Provider p2 ON p2.user_id = u2.user_id
            LEFT JOIN Recipient_Organization o2 ON o2.user_id = u2.user_id
           WHERE u2.user_id = c.reported_user_id)),
       c.resolution_note
FROM User_Complaint c
JOIN User_Account u ON u.user_id=c.filed_by
LEFT JOIN Administrator a ON a.user_id=u.user_id
LEFT JOIN Food_Provider p ON p.user_id=u.user_id
LEFT JOIN Recipient_Organization o ON o.user_id=u.user_id
ORDER BY CASE c.complaint_status WHEN 'Open' THEN 0 WHEN 'Under Review' THEN 1 ELSE 2 END, c.complaint_date DESC",
            r => new ComplaintRow(
                r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetDateTime(4),
                r.GetString(5), r.IsDBNull(6) ? null : r.GetString(6), r.IsDBNull(7) ? null : r.GetString(7)));

        var searched = string.IsNullOrEmpty(Query)
            ? all
            : all.Where(c =>
                c.Subject.Contains(Query, StringComparison.OrdinalIgnoreCase) ||
                c.Description.Contains(Query, StringComparison.OrdinalIgnoreCase) ||
                c.FiledBy.Contains(Query, StringComparison.OrdinalIgnoreCase) ||
                c.Target.Contains(Query, StringComparison.OrdinalIgnoreCase)).ToList();

        TotalCount = searched.Count;
        foreach (var s in AllowedStatuses)
            Counts[s] = searched.Count(c => c.Status == s);

        Complaints = ActiveFilter == "All"
            ? searched
            : searched.Where(c => c.Status == ActiveFilter).ToList();
    }

    public record ComplaintRow(int Id, string Subject, string Description, string Status, DateTime Date, string FiledBy,
        string? TargetName, string? ResolutionNote)
    {
        public string Target => TargetName ?? "Not specified";
        public bool IsClosed => Status is "Resolved" or "Dismissed";
    }
}
