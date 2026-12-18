using System.Data;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Admin.Requests;

public class IndexModel : PageModel
{
    private readonly Database _db;
    public static readonly string[] AllowedStatuses = { "Pending", "Accepted", "Rejected", "Cancelled" };

    public IndexModel(Database db) => _db = db;

    [BindProperty(SupportsGet = true)]
    public string? Filter { get; set; }

    [BindProperty(SupportsGet = true, Name = "q")]
    public string? Q { get; set; }

    public string Query => AdminUi.CleanQuery(Q);
    public List<RequestRow> Requests { get; private set; } = new();
    public Dictionary<string, int> Counts { get; private set; } = new(StringComparer.OrdinalIgnoreCase);
    public int TotalCount { get; private set; }
    public string ActiveFilter => AllowedStatuses.Contains(Filter) ? Filter! : "All";

    public IActionResult OnGetSuggest(string? q)
    {
        var term = AdminUi.CleanQuery(q);
        if (term.Length == 0) return new JsonResult(Array.Empty<string>());
        var like = new SqlParameter("@q", SqlDbType.NVarChar, 120) { Value = AdminUi.EscapeLike(term) + "%" };
        const string sql = @"
SELECT TOP 8 s FROM (
    SELECT l.title AS s
    FROM Collection_Request r
    JOIN Food_Listing l ON l.listing_id = r.listing_id
    WHERE l.title LIKE @q ESCAPE '\'
    UNION
    SELECT p.business_name AS s
    FROM Collection_Request r
    JOIN Food_Listing l ON l.listing_id = r.listing_id
    JOIN Food_Provider p ON p.user_id = l.provider_id
    WHERE p.business_name LIKE @q ESCAPE '\'
    UNION
    SELECT o.organization_name AS s
    FROM Collection_Request r
    JOIN Recipient_Organization o ON o.user_id = r.recipient_id
    WHERE o.organization_name LIKE @q ESCAPE '\'
) x ORDER BY s";
        return new JsonResult(_db.Query(sql, r => r.GetString(0), like));
    }

    public void OnGet()
    {
        var hasQ = Query.Length > 0;
        var like = new SqlParameter("@like", SqlDbType.NVarChar, 120) { Value = "%" + AdminUi.EscapeLike(Query) + "%" };

        var all = _db.Query(@"
SELECT r.request_id,l.title,p.business_name,o.organization_name,r.request_date,r.request_status,
       c.collection_status,c.scheduled_time
FROM Collection_Request r
JOIN Food_Listing l ON l.listing_id=r.listing_id
JOIN Food_Provider p ON p.user_id=l.provider_id
JOIN Recipient_Organization o ON o.user_id=r.recipient_id
LEFT JOIN Scheduled_Collection c ON c.request_id=r.request_id
WHERE (@hasQ = 0
   OR l.title LIKE @like ESCAPE '\'
   OR p.business_name LIKE @like ESCAPE '\'
   OR o.organization_name LIKE @like ESCAPE '\')
ORDER BY r.request_date DESC",
            r => new RequestRow(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetDateTime(4),
                r.GetString(5), r.IsDBNull(6) ? null : r.GetString(6), r.IsDBNull(7) ? null : r.GetDateTime(7)),
            new SqlParameter("@hasQ", hasQ ? 1 : 0), like);

        TotalCount = all.Count;
        foreach (var s in AllowedStatuses)
            Counts[s] = all.Count(x => x.Status == s);

        Requests = ActiveFilter == "All"
            ? all
            : all.Where(x => x.Status == ActiveFilter).ToList();
    }

    public record RequestRow(int Id, string Listing, string Provider, string Recipient, DateTime Date, string Status, string? CollectionStatus, DateTime? Scheduled);
}
