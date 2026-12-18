using System.Data;
using System.Security.Claims;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Admin.Listings;

public class IndexModel : PageModel
{
    private readonly Database _db;
    public IndexModel(Database db) => _db = db;

    public string[] Filters { get; } = { "All", "Available", "Reserved", "Collected", "Expired", "Removed" };

    [BindProperty(SupportsGet = true)]
    public string? Filter { get; set; }

    [BindProperty(SupportsGet = true, Name = "q")]
    public string? Q { get; set; }

    public string Query => AdminUi.CleanQuery(Q);
    public List<ListingRow> Visible { get; private set; } = new();
    public Dictionary<string, int> Counts { get; private set; } = new();

    public void OnGet()
    {
        var all = _db.Query(@"
SELECT l.listing_id, l.title, p.business_name, l.listing_status, l.created_at, l.expiry_date, l.removal_reason,
       (SELECT COUNT(*) FROM Collection_Request r WHERE r.listing_id = l.listing_id)
FROM Food_Listing l JOIN Food_Provider p ON p.user_id = l.provider_id
ORDER BY l.created_at DESC",
            r => new ListingRow(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetDateTime(4),
                r.GetDateTime(5), r.IsDBNull(6) ? null : r.GetString(6), r.GetInt32(7)));

        Filter = Filters.Contains(Filter) ? Filter : "All";
        var searched = string.IsNullOrEmpty(Query)
            ? all
            : all.Where(l =>
                l.Title.Contains(Query, StringComparison.OrdinalIgnoreCase) ||
                l.Provider.Contains(Query, StringComparison.OrdinalIgnoreCase)).ToList();

        Counts = Filters.ToDictionary(f => f, f => f == "All" ? searched.Count : searched.Count(l => l.Shown == f));
        Visible = Filter == "All" ? searched : searched.Where(l => l.Shown == Filter).ToList();
    }

    public IActionResult OnGetSuggest(string? q)
    {
        var term = AdminUi.CleanQuery(q);
        if (term.Length == 0) return new JsonResult(Array.Empty<string>());
        var like = new SqlParameter("@q", SqlDbType.NVarChar, 120) { Value = AdminUi.EscapeLike(term) + "%" };
        const string sql = @"
SELECT TOP 8 s FROM (
    SELECT l.title AS s FROM Food_Listing l WHERE l.title LIKE @q ESCAPE '\'
    UNION
    SELECT p.business_name AS s FROM Food_Provider p WHERE p.business_name LIKE @q ESCAPE '\'
) x ORDER BY s";
        return new JsonResult(_db.Query(sql, r => r.GetString(0), like));
    }

    public IActionResult OnPostRemove(int listingId, string? reason)
    {
        reason = reason?.Trim();
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 255)
        {
            TempData["Error"] = "Enter a removal reason (maximum 255 characters).";
            return RedirectToPage(new { filter = Filter, q = string.IsNullOrEmpty(Query) ? null : Query });
        }
        var admin = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var rows = _db.Execute(@"
UPDATE Food_Listing SET listing_status='Removed', removed_by=@admin,
 removal_reason=@reason, removal_date=SYSDATETIME()
WHERE listing_id=@id AND listing_status IN ('Available','Reserved')",
            new SqlParameter("@admin", admin), new SqlParameter("@reason", reason), new SqlParameter("@id", listingId));
        TempData[rows > 0 ? "Success" : "Error"] = rows > 0 ? "Listing removed." : "Only available or reserved listings can be removed.";
        return RedirectToPage(new { filter = Filter, q = string.IsNullOrEmpty(Query) ? null : Query });
    }

    public record ListingRow(int Id, string Title, string Provider, string Status, DateTime Created, DateTime Expiry, string? RemovalReason, int Requests)
    {
        public string Shown => Status == "Available" && Expiry <= DateTime.Now ? "Expired" : Status;
        public bool CanRemove => (Status == "Available" || Status == "Reserved") && Shown != "Expired";
    }
}
