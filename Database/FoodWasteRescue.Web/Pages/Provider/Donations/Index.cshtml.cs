using System.Data;
using System.Security.Claims;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Provider.Donations;

public class IndexModel : PageModel
{
    private static readonly string[] Statuses = { "Available", "Reserved", "Collected", "Expired", "Removed" };

    private readonly Database _db;

    public IndexModel(Database db)
    {
        _db = db;
    }

    private int ProviderId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [BindProperty(SupportsGet = true)]
    public string? Status { get; set; }

    [BindProperty(SupportsGet = true, Name = "q")]
    public string? Q { get; set; }

    public List<ListingRow> Listings { get; private set; } = new();

    public Dictionary<string, int> Counts { get; private set; } = new();

    public int Total => Counts.Values.Sum();

    public void OnGet()
    {
        Status = Normalize(Status);
        Q = CleanQuery(Q);
        Load();
    }

    public IActionResult OnPostDelete(int id, string? status, string? q)
    {
        try
        {
            var rows = _db.Execute(
                @"DELETE f
                  FROM Food_Listing f
                  WHERE f.listing_id = @id
                    AND f.provider_id = @p
                    AND f.listing_status <> 'Removed'
                    AND NOT EXISTS (SELECT 1 FROM Collection_Request r WHERE r.listing_id = f.listing_id)",
                new SqlParameter("@id", id),
                new SqlParameter("@p", ProviderId));

            if (rows > 0)
                TempData["Success"] = "The listing was deleted.";
            else
                TempData["Error"] = "This listing cannot be deleted. It has requests, was removed by an admin, or no longer exists.";
        }
        catch (SqlException ex) when (ex.Number == 547)
        {
            TempData["Error"] = "This listing is referenced by other records and cannot be deleted.";
        }
        return RedirectToPage(new { status = Normalize(status), q = CleanQuery(q) });
    }
        public IActionResult OnGetSuggest(string? q)
    {
        q = CleanQuery(q);
        if (q is null)
        {
            return new JsonResult(Array.Empty<string>());
        }

        var like = new SqlParameter("@q", SqlDbType.NVarChar, 120)
        {
            Value = EscapeLike(q) + "%"
        };

        const string sql = @"
SELECT TOP 8 s
FROM (
    SELECT f.title AS s FROM Food_Listing f
    WHERE f.provider_id = @p AND f.title LIKE @q ESCAPE '\'
    UNION
    SELECT l.location_name FROM Pickup_Location l
    WHERE l.provider_id = @p AND l.location_name LIKE @q ESCAPE '\'
) x
ORDER BY s";

        var list = _db.Query(sql, r => r.GetString(0), new SqlParameter("@p", ProviderId), like);
        return new JsonResult(list);
    }

    private static string? Normalize(string? s) => s is not null && Statuses.Contains(s) ? s : null;

    private static string? CleanQuery(string? s)
    {
        s = s?.Trim();
        if (string.IsNullOrEmpty(s))
        {
            return null;
        }
        return s.Length > 100 ? s[..100] : s;
    }

    private static string EscapeLike(string s) =>
        s.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_").Replace("[", "\\[");

    private void Load()
    {
        var pid = new SqlParameter("@p", ProviderId);

        var statusParam = new SqlParameter("@status", SqlDbType.VarChar, 10)
        {
            Value = (object?)Status ?? DBNull.Value
        };
        var queryParam = new SqlParameter("@q", SqlDbType.NVarChar, 120)
        {
            Value = Q is null ? DBNull.Value : "%" + EscapeLike(Q) + "%"
        };

        const string sql = @"
SELECT f.listing_id, f.title, l.location_name, e.st,
       f.pickup_window_start, f.pickup_window_end, f.expiry_date,
       (SELECT COUNT(*) FROM Listing_Food_Item i WHERE i.listing_id = f.listing_id) AS item_count,
       (SELECT COUNT(*) FROM Collection_Request r WHERE r.listing_id = f.listing_id) AS request_count,
       (SELECT COUNT(*) FROM Collection_Request r WHERE r.listing_id = f.listing_id AND r.request_status = 'Pending') AS pending_count,
       SYSDATETIME() AS now_db
FROM Food_Listing f
JOIN Pickup_Location l ON l.location_id = f.location_id
CROSS APPLY (SELECT CASE WHEN f.listing_status = 'Available' AND f.expiry_date < SYSDATETIME() THEN 'Expired' ELSE f.listing_status END AS st) e
WHERE f.provider_id = @p
  AND (@status IS NULL OR e.st = @status)
  AND (@q IS NULL OR f.title LIKE @q ESCAPE '\' OR l.location_name LIKE @q ESCAPE '\')
ORDER BY f.created_at DESC";

        Listings = _db.Query(
            sql,
            r => new ListingRow(
                r.GetInt32(0),
                r.GetString(1),
                r.GetString(2),
                r.GetString(3),
                r.GetDateTime(4),
                r.GetDateTime(5),
                r.GetDateTime(6),
                r.GetInt32(7),
                r.GetInt32(8),
                r.GetInt32(9),
                r.GetDateTime(10)),
            pid,
            statusParam,
            queryParam);

        Counts = _db.Query(
                "SELECT e.st, COUNT(*) FROM Food_Listing f CROSS APPLY (SELECT CASE WHEN f.listing_status = 'Available' AND f.expiry_date < SYSDATETIME() THEN 'Expired' ELSE f.listing_status END AS st) e WHERE f.provider_id = @p GROUP BY e.st",
                r => (Status: r.GetString(0), Count: r.GetInt32(1)),
                new SqlParameter("@p", ProviderId))
            .ToDictionary(x => x.Status, x => x.Count);
    }

    public record ListingRow(
        int Id,
        string Title,
        string Location,
        string Status,
        DateTime WindowStart,
        DateTime WindowEnd,
        DateTime Expiry,
        int ItemCount,
        int RequestCount,
        int PendingCount,
        DateTime Now);
}
