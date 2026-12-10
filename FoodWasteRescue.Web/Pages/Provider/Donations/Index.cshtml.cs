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

    public List<ListingRow> Listings { get; private set; } = new();

    public Dictionary<string, int> Counts { get; private set; } = new();

    public int Total => Counts.Values.Sum();

    public void OnGet()
    {
        Status = Normalize(Status);
        Load();
    }

    public IActionResult OnPostDelete(int id, string? status)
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
        return RedirectToPage(new { status = Normalize(status) });
    }

    private static string? Normalize(string? s) => s is not null && Statuses.Contains(s) ? s : null;

    private void Load()
    {
        var pid = new SqlParameter("@p", ProviderId);

        var statusParam = new SqlParameter("@status", SqlDbType.VarChar, 10)
        {
            Value = (object?)Status ?? DBNull.Value
        };

        const string sql = @"
SELECT f.listing_id, f.title, l.location_name, f.listing_status,
       f.pickup_window_start, f.pickup_window_end, f.expiry_date,
       (SELECT COUNT(*) FROM Listing_Food_Item i WHERE i.listing_id = f.listing_id) AS item_count,
       (SELECT COUNT(*) FROM Collection_Request r WHERE r.listing_id = f.listing_id) AS request_count,
       (SELECT COUNT(*) FROM Collection_Request r WHERE r.listing_id = f.listing_id AND r.request_status = 'Pending') AS pending_count,
       CASE WHEN f.listing_status = 'Available' AND f.expiry_date < SYSDATETIME() THEN 1 ELSE 0 END AS past_expiry
FROM Food_Listing f
JOIN Pickup_Location l ON l.location_id = f.location_id
WHERE f.provider_id = @p
  AND (@status IS NULL OR f.listing_status = @status)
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
                r.GetInt32(10) == 1),
            pid,
            statusParam);

        Counts = _db.Query(
                "SELECT listing_status, COUNT(*) FROM Food_Listing WHERE provider_id = @p GROUP BY listing_status",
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
        bool PastExpiry);
}
