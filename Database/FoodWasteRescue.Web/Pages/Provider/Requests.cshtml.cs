using System.Security.Claims;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Provider;

public class RequestsModel : PageModel
{
    private readonly Database _db;
    public RequestsModel(Database db) => _db = db;

    public List<RequestRow> Requests { get; private set; } = new();
    public List<CollectionRow> Collections { get; private set; } = new();

    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public void OnGet()
    {
        const string requestsSql = @"
SELECT r.request_id, l.title, o.organization_name, o.contact_person, r.request_date, r.message
FROM Collection_Request r
JOIN Food_Listing l ON l.listing_id = r.listing_id
JOIN Recipient_Organization o ON o.user_id = r.recipient_id
WHERE l.provider_id = @me AND r.request_status = 'Pending'
ORDER BY r.request_date";

        Requests = _db.Query(requestsSql, r => new RequestRow(
                r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetDateTime(4),
                r.IsDBNull(5) ? null : r.GetString(5)),
            new SqlParameter("@me", UserId));

        const string collectionsSql = @"
SELECT c.collection_id, l.title, o.organization_name, c.scheduled_time, l.pickup_window_end,
       c.collection_status, c.provider_confirmed_at, c.recipient_confirmed_at, f.rating, f.comment
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
JOIN Recipient_Organization o ON o.user_id = r.recipient_id
LEFT JOIN Collection_Feedback f ON f.collection_id = c.collection_id
WHERE l.provider_id = @me
ORDER BY c.scheduled_time DESC";

        Collections = _db.Query(collectionsSql, r => new CollectionRow(
                r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetDateTime(3), r.GetDateTime(4),
                r.GetString(5), !r.IsDBNull(6), !r.IsDBNull(7),
                r.IsDBNull(8) ? null : r.GetInt32(8),
                r.IsDBNull(9) ? null : r.GetString(9)),
            new SqlParameter("@me", UserId));
    }

    public IActionResult OnPostAccept(int requestId)
    {
        const string sql = @"
SET NOCOUNT ON; SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @listing INT, @ok INT = 0;
DECLARE @others TABLE (request_id INT, recipient_id INT);

SELECT @listing = listing_id FROM Collection_Request WHERE request_id = @id;

-- reserving first locks the listing, so two requests cannot both be accepted
UPDATE Food_Listing SET listing_status = 'Reserved'
WHERE listing_id = @listing AND provider_id = @me AND listing_status = 'Available'
  AND expiry_date > SYSDATETIME() AND pickup_window_end > SYSDATETIME();

IF @@ROWCOUNT = 1
BEGIN
    UPDATE Collection_Request SET request_status = 'Accepted'
    WHERE request_id = @id AND request_status = 'Pending';
    SET @ok = @@ROWCOUNT;
END

IF @ok = 0
BEGIN
    ROLLBACK;
    SELECT 0;
    RETURN;
END

INSERT INTO Scheduled_Collection (scheduled_time, request_id)
SELECT CASE WHEN pickup_window_start > SYSDATETIME() THEN pickup_window_start ELSE SYSDATETIME() END, @id
FROM Food_Listing WHERE listing_id = @listing;

UPDATE Collection_Request SET request_status = 'Rejected'
OUTPUT inserted.request_id, inserted.recipient_id INTO @others
WHERE listing_id = @listing AND request_status = 'Pending';

INSERT INTO Request_Status_Log (request_id, log_no, new_status)
SELECT x.request_id,
       ISNULL((SELECT MAX(log_no) FROM Request_Status_Log g WHERE g.request_id = x.request_id), 0) + 1,
       x.status
FROM (SELECT @id AS request_id, 'Accepted' AS status
      UNION ALL SELECT request_id, 'Rejected' FROM @others) x;

INSERT INTO User_Notification (notification_type, message, user_id)
SELECT 'Request Accepted', N'Your request for ' + l.title + N' was accepted.', r.recipient_id
FROM Collection_Request r JOIN Food_Listing l ON l.listing_id = r.listing_id
WHERE r.request_id = @id;

INSERT INTO User_Notification (notification_type, message, user_id)
SELECT 'Request Rejected', N'Your request for ' + l.title + N' was rejected.', o.recipient_id
FROM @others o JOIN Food_Listing l ON l.listing_id = @listing;

COMMIT;
SELECT 1;";

        var ok = Run(sql, requestId);
        if (ok == 1) TempData["Success"] = "Request accepted and pickup scheduled.";
        else TempData["Error"] = "This request can no longer be accepted.";
        return RedirectToPage();
    }

    public IActionResult OnPostReject(int requestId)
    {
        const string sql = @"
SET NOCOUNT ON; SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @rows INT;

UPDATE r SET request_status = 'Rejected'
FROM Collection_Request r
JOIN Food_Listing l ON l.listing_id = r.listing_id
WHERE r.request_id = @id AND l.provider_id = @me AND r.request_status = 'Pending';
SET @rows = @@ROWCOUNT;

IF @rows = 1
BEGIN
    INSERT INTO Request_Status_Log (request_id, log_no, new_status)
    SELECT @id, ISNULL(MAX(log_no), 0) + 1, 'Rejected' FROM Request_Status_Log WHERE request_id = @id;

    INSERT INTO User_Notification (notification_type, message, user_id)
    SELECT 'Request Rejected', N'Your request for ' + l.title + N' was rejected.', r.recipient_id
    FROM Collection_Request r JOIN Food_Listing l ON l.listing_id = r.listing_id
    WHERE r.request_id = @id;
END
COMMIT;
SELECT @rows;";

        if (Run(sql, requestId) == 1) TempData["Success"] = "Request rejected.";
        else TempData["Error"] = "This request is no longer pending.";
        return RedirectToPage();
    }

    public IActionResult OnPostConfirm(int collectionId)
    {
        const string sql = @"
SET NOCOUNT ON; SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @rows INT;

UPDATE c SET provider_confirmed_at = SYSDATETIME()
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
WHERE c.collection_id = @id AND l.provider_id = @me
  AND c.collection_status = 'Scheduled' AND c.provider_confirmed_at IS NULL;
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

        if (Run(sql, collectionId) == 1) TempData["Success"] = "Handover confirmed.";
        else TempData["Error"] = "This pickup cannot be confirmed.";
        return RedirectToPage();
    }

    public IActionResult OnPostMissed(int collectionId)
    {
        const string sql = @"
SET NOCOUNT ON; SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @rows INT;

UPDATE c SET collection_status = 'Missed'
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
WHERE c.collection_id = @id AND l.provider_id = @me AND c.collection_status = 'Scheduled'
  AND c.recipient_confirmed_at IS NULL AND l.pickup_window_end < SYSDATETIME();
SET @rows = @@ROWCOUNT;

IF @rows = 1
    UPDATE l SET listing_status = 'Expired'
    FROM Food_Listing l
    JOIN Collection_Request r ON r.listing_id = l.listing_id
    JOIN Scheduled_Collection c ON c.request_id = r.request_id
    WHERE c.collection_id = @id AND l.listing_status = 'Reserved';
COMMIT;
SELECT @rows;";

        if (Run(sql, collectionId) == 1) TempData["Success"] = "Pickup marked as missed.";
        else TempData["Error"] = "You can mark it missed only after the pickup window ends.";
        return RedirectToPage();
    }

    private int Run(string sql, int id) => _db.Scalar<int>(sql,
        new SqlParameter("@id", id),
        new SqlParameter("@me", UserId));

    public record RequestRow(int Id, string Title, string Organization, string Contact, DateTime Date, string? Message);

    public record CollectionRow(int Id, string Title, string Organization, DateTime Time, DateTime WindowEnd,
        string Status, bool ProviderConfirmed, bool RecipientConfirmed, int? Rating, string? Comment);
}
