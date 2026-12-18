using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FoodWasteRescue.Web.Pages.Admin.Requests;

public class IndexModel : PageModel
{
    private readonly Database _db;
    public IndexModel(Database db) => _db = db;
    public List<RequestRow> Requests { get; private set; } = new();

    public void OnGet()
    {
        Requests = _db.Query(@"
SELECT r.request_id,l.title,p.business_name,o.organization_name,r.request_date,r.request_status,
       c.collection_status,c.scheduled_time
FROM Collection_Request r
JOIN Food_Listing l ON l.listing_id=r.listing_id
JOIN Food_Provider p ON p.user_id=l.provider_id
JOIN Recipient_Organization o ON o.user_id=r.recipient_id
LEFT JOIN Scheduled_Collection c ON c.request_id=r.request_id
ORDER BY r.request_date DESC",
            r => new RequestRow(r.GetInt32(0),r.GetString(1),r.GetString(2),r.GetString(3),r.GetDateTime(4),
                r.GetString(5),r.IsDBNull(6)?null:r.GetString(6),r.IsDBNull(7)?null:r.GetDateTime(7)));
    }

    public record RequestRow(int Id,string Listing,string Provider,string Recipient,DateTime Date,string Status,string? CollectionStatus,DateTime? Scheduled);
}
