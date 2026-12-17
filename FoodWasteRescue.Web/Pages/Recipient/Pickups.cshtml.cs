using System.Security.Claims;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Recipient;

public class PickupsModel : PageModel
{
    private readonly Database _db;
    public PickupsModel(Database db) => _db = db;

    public List<PickupRow> Pickups { get; private set; } = new();

    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public void OnGet()
    {
        const string sql = @"
SELECT c.collection_id, l.title, p.business_name,
       loc.street + N', ' + loc.area + N', ' + loc.city,
       c.scheduled_time, l.pickup_window_end, c.collection_status,
       c.provider_confirmed_at, c.recipient_confirmed_at, f.rating, f.comment,
       (SELECT STRING_AGG(CAST(CONCAT(i.item_name, N' · ', FORMAT(i.quantity, '0.##'), N' ', i.unit) AS NVARCHAR(MAX)), N'|')
        FROM Listing_Food_Item i WHERE i.listing_id = l.listing_id)
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
JOIN Food_Provider p ON p.user_id = l.provider_id
JOIN Pickup_Location loc ON loc.location_id = l.location_id
LEFT JOIN Collection_Feedback f ON f.collection_id = c.collection_id
WHERE r.recipient_id = @me
ORDER BY c.scheduled_time DESC";

        Pickups = _db.Query(sql, r => new PickupRow(
                r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3),
                r.GetDateTime(4), r.GetDateTime(5), r.GetString(6),
                !r.IsDBNull(7), !r.IsDBNull(8),
                r.IsDBNull(9) ? null : r.GetInt32(9),
                r.IsDBNull(10) ? null : r.GetString(10),
                r.IsDBNull(11) ? null : r.GetString(11)),
            new SqlParameter("@me", UserId));
    }

    public static string Window(DateTime s, DateTime e) =>
        s.Date == e.Date ? $"{s:dd MMM} · {s:HH:mm} - {e:HH:mm}" : $"{s:dd MMM HH:mm} - {e:dd MMM HH:mm}";

    public IActionResult OnPostConfirm(int collectionId)
    {
        const string sql = @"
SET NOCOUNT ON; SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @rows INT;

UPDATE c SET recipient_confirmed_at = SYSDATETIME()
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
WHERE c.collection_id = @id AND r.recipient_id = @me
  AND c.collection_status = 'Scheduled' AND c.recipient_confirmed_at IS NULL;
SET @rows = @@ROWCOUNT;

IF @rows = 1
BEGIN
    UPDATE Scheduled_Collection SET collection_status = 'Completed'
    WHERE collection_id = @id AND provider_confirmed_at IS NOT NULL AND recipient_confirmed_at IS NOT NULL;

    IF @@ROWCOUNT = 1
        UPDATE l SET listing_status = 'Collected'
        FROM Food_Listing l
        JOIN Collection_Request r ON r.listing_id = l.listing_id
        JOIN Scheduled_Collection c ON c.request_id = r.request_id
        WHERE c.collection_id = @id AND l.listing_status = 'Reserved';
END
COMMIT;
SELECT @rows;";

        var rows = _db.Scalar<int>(sql,
            new SqlParameter("@id", collectionId),
            new SqlParameter("@me", UserId));

        if (rows == 1) TempData["Success"] = "Pickup confirmed.";
        else TempData["Error"] = "This pickup cannot be confirmed.";
        return RedirectToPage();
    }

    public IActionResult OnPostFeedback(int collectionId, int rating, string? comment)
    {
        comment = comment?.Trim();
        if (rating < 1 || rating > 5 || comment?.Length > 500)
        {
            TempData["Error"] = "Choose a rating from 1 to 5 and keep the comment under 500 characters.";
            return RedirectToPage();
        }

        const string sql = @"
INSERT INTO Collection_Feedback (rating, comment, collection_id)
SELECT @rating, @comment, c.collection_id
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
WHERE c.collection_id = @id AND r.recipient_id = @me AND c.collection_status = 'Completed'
  AND NOT EXISTS (SELECT 1 FROM Collection_Feedback f WHERE f.collection_id = c.collection_id);";

        var rows = _db.Execute(sql,
            new SqlParameter("@id", collectionId),
            new SqlParameter("@me", UserId),
            new SqlParameter("@rating", rating),
            new SqlParameter("@comment", string.IsNullOrEmpty(comment) ? (object)DBNull.Value : comment));

        if (rows == 1) TempData["Success"] = "Thanks for your feedback.";
        else TempData["Error"] = "Feedback is allowed once, after a completed pickup.";
        return RedirectToPage();
    }

    public record PickupRow(int Id, string Title, string Provider, string Address, DateTime Time, DateTime WindowEnd,
        string Status, bool ProviderConfirmed, bool RecipientConfirmed, int? Rating, string? Comment, string? Items);
}
