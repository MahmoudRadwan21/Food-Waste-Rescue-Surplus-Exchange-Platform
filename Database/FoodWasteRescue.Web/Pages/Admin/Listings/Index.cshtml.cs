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
    public List<ListingRow> Listings { get; private set; } = new();

    public void OnGet()
    {
        Listings = _db.Query(@"
SELECT l.listing_id,l.title,p.business_name,l.listing_status,l.created_at,l.expiry_date,l.removal_reason,
       (SELECT COUNT(*) FROM Collection_Request r WHERE r.listing_id=l.listing_id)
FROM Food_Listing l JOIN Food_Provider p ON p.user_id=l.provider_id
ORDER BY l.created_at DESC",
            r => new ListingRow(r.GetInt32(0),r.GetString(1),r.GetString(2),r.GetString(3),r.GetDateTime(4),
                r.GetDateTime(5),r.IsDBNull(6)?null:r.GetString(6),r.GetInt32(7)));
    }

    public IActionResult OnPostRemove(int listingId, string? reason)
    {
        reason = reason?.Trim();
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 255)
        {
            TempData["Error"] = "Enter a removal reason (maximum 255 characters).";
            return RedirectToPage();
        }
        var admin = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var rows = _db.Execute(@"
UPDATE Food_Listing SET listing_status='Removed', removed_by=@admin,
 removal_reason=@reason, removal_date=SYSDATETIME()
WHERE listing_id=@id AND listing_status IN ('Available','Reserved')",
            new SqlParameter("@admin",admin),new SqlParameter("@reason",reason),new SqlParameter("@id",listingId));
        TempData[rows > 0 ? "Success" : "Error"] = rows > 0 ? "Listing removed." : "Only available or reserved listings can be removed.";
        return RedirectToPage();
    }

    public record ListingRow(int Id,string Title,string Provider,string Status,DateTime Created,DateTime Expiry,string? RemovalReason,int Requests);
}
