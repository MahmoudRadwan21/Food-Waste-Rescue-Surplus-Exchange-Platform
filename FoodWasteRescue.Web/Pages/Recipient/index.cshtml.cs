using System.Security.Claims;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Recipient;

public class IndexModel : PageModel
{
    private readonly Database _db;
    public IndexModel(Database db) => _db = db;

    [BindProperty(SupportsGet = true)]
    public string? Search { get; set; }

    public List<ListingRow> Listings { get; private set; } = new();

    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public void OnGet()
    {
        const string sql = @"
SELECT l.listing_id, l.title, l.description, p.business_name,
       loc.location_name + N', ' + loc.area + N', ' + loc.city,
       l.pickup_window_start, l.pickup_window_end, l.expiry_date, l.storage_conditions,
       (SELECT STRING_AGG(CAST(CONCAT(i.item_name, N' (', FORMAT(i.quantity, '0.##'), N' ', i.unit, N')',
                   CASE WHEN i.allergen_notes IS NULL THEN N'' ELSE N' - allergens: ' + i.allergen_notes END)
                   AS NVARCHAR(MAX)), N'; ')
        FROM Listing_Food_Item i WHERE i.listing_id = l.listing_id),
       (SELECT TOP 1 r.request_status FROM Collection_Request r
        WHERE r.listing_id = l.listing_id AND r.recipient_id = @me
              AND r.request_status IN ('Pending','Accepted'))
FROM Food_Listing l
JOIN Food_Provider p ON p.user_id = l.provider_id
JOIN User_Account u ON u.user_id = p.user_id AND u.account_status = 'Active'
JOIN Pickup_Location loc ON loc.location_id = l.location_id
WHERE l.listing_status = 'Available'
  AND l.expiry_date > SYSDATETIME() AND l.pickup_window_end > SYSDATETIME()
  AND (@q = N'' OR l.title LIKE N'%' + @q + N'%' OR p.business_name LIKE N'%' + @q + N'%'
       OR loc.area LIKE N'%' + @q + N'%')
ORDER BY l.pickup_window_end";

        Listings = _db.Query(sql, r => new ListingRow(
                r.GetInt32(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2),
                r.GetString(3), r.GetString(4), r.GetDateTime(5), r.GetDateTime(6),
                r.GetDateTime(7), r.GetString(8),
                r.IsDBNull(9) ? null : r.GetString(9),
                r.IsDBNull(10) ? null : r.GetString(10)),
            new SqlParameter("@me", UserId),
            new SqlParameter("@q", Search?.Trim() ?? ""));
    }

    public IActionResult OnPostRequest(int listingId, string? message)
    {
        message = message?.Trim();
        if (message?.Length > 500)
        {
            TempData["Error"] = "The message is too long (500 characters max).";
            return RedirectToPage();
        }

        const string sql = @"
SET NOCOUNT ON; SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @id INT;

INSERT INTO Collection_Request (message, recipient_id, listing_id)
SELECT @message, @me, l.listing_id
FROM Food_Listing l WITH (UPDLOCK)
WHERE l.listing_id = @listing AND l.listing_status = 'Available'
  AND l.expiry_date > SYSDATETIME() AND l.pickup_window_end > SYSDATETIME()
  AND NOT EXISTS (SELECT 1 FROM Collection_Request r
                  WHERE r.listing_id = l.listing_id AND r.recipient_id = @me
                        AND r.request_status IN ('Pending','Accepted'));

IF @@ROWCOUNT = 1
BEGIN
    SET @id = SCOPE_IDENTITY();
    INSERT INTO Request_Status_Log (request_id, log_no, new_status) VALUES (@id, 1, 'Pending');
    INSERT INTO User_Notification (notification_type, message, user_id)
    SELECT 'Request Received', o.organization_name + N' requested ' + l.title, l.provider_id
    FROM Food_Listing l
    JOIN Recipient_Organization o ON o.user_id = @me
    WHERE l.listing_id = @listing;
END
COMMIT;
SELECT ISNULL(@id, 0);";

        var id = _db.Scalar<int>(sql,
            new SqlParameter("@listing", listingId),
            new SqlParameter("@me", UserId),
            new SqlParameter("@message", string.IsNullOrEmpty(message) ? (object)DBNull.Value : message));

        if (id > 0) TempData["Success"] = "Request sent.";
        else TempData["Error"] = "This listing is no longer available, or you already requested it.";
        return RedirectToPage();
    }

    public record ListingRow(int Id, string Title, string? Description, string Provider, string Place,
        DateTime Start, DateTime End, DateTime Expiry, string Storage, string? Items, string? MyStatus);
}
