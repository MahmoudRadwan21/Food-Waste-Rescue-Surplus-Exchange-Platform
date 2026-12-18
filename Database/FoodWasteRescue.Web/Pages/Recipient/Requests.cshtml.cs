using System.Security.Claims;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Recipient;

public class RequestsModel : PageModel
{
    private readonly Database _db;
    public RequestsModel(Database db) => _db = db;

    public List<RequestRow> Requests { get; private set; } = new();

    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public void OnGet()
    {
        const string sql = @"
SELECT r.request_id, l.title, p.business_name, r.request_date, r.request_status, r.message
FROM Collection_Request r
JOIN Food_Listing l ON l.listing_id = r.listing_id
JOIN Food_Provider p ON p.user_id = l.provider_id
WHERE r.recipient_id = @me
ORDER BY r.request_date DESC";

        Requests = _db.Query(sql, r => new RequestRow(
                r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetDateTime(3), r.GetString(4),
                r.IsDBNull(5) ? null : r.GetString(5)),
            new SqlParameter("@me", UserId));
    }

    public IActionResult OnPostCancel(int requestId)
    {
        const string sql = @"
SET NOCOUNT ON; SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @rows INT;

UPDATE Collection_Request SET request_status = 'Cancelled'
WHERE request_id = @id AND recipient_id = @me AND request_status = 'Pending';
SET @rows = @@ROWCOUNT;

IF @rows = 1
    INSERT INTO Request_Status_Log (request_id, log_no, new_status)
    SELECT @id, ISNULL(MAX(log_no), 0) + 1, 'Cancelled' FROM Request_Status_Log WHERE request_id = @id;
COMMIT;
SELECT @rows;";

        var rows = _db.Scalar<int>(sql,
            new SqlParameter("@id", requestId),
            new SqlParameter("@me", UserId));

        if (rows == 1) TempData["Success"] = "Request cancelled.";
        else TempData["Error"] = "Only pending requests can be cancelled.";
        return RedirectToPage();
    }

    public record RequestRow(int Id, string Title, string Provider, DateTime Date, string Status, string? Message);
}
