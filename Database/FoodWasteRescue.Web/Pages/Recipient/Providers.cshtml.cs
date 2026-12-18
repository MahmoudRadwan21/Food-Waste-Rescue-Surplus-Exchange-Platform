using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;
namespace FoodWasteRescue.Web.Pages.Recipient;
public class ProvidersModel : PageModel
{
    private static readonly string[] Types = { "Restaurant", "Supermarket", "Bakery", "Other" };
    private const string ListSql = @"
SELECT p.business_name, p.business_type,
       (SELECT STRING_AGG(a.area, N', ') WITHIN GROUP (ORDER BY a.area)
        FROM (SELECT DISTINCT area FROM Pickup_Location WHERE provider_id = p.user_id) a) AS areas,
       (SELECT COUNT(*) FROM Food_Listing l
        WHERE l.provider_id = p.user_id AND l.listing_status = 'Available'
          AND l.expiry_date > SYSDATETIME() AND l.pickup_window_end > SYSDATETIME()) AS available_now,
       (SELECT COUNT(*) FROM Scheduled_Collection sc
        JOIN Collection_Request r ON r.request_id = sc.request_id
        JOIN Food_Listing l ON l.listing_id = r.listing_id
        WHERE l.provider_id = p.user_id AND sc.collection_status = 'Completed') AS completed,
       fb.avg_rating, fb.rating_count
FROM Food_Provider p
JOIN User_Account u ON u.user_id = p.user_id AND u.account_status = 'Active'
OUTER APPLY (SELECT CAST(ROUND(AVG(CAST(f.rating AS FLOAT)), 1) AS DECIMAL(3,1)) AS avg_rating, COUNT(*) AS rating_count
             FROM Collection_Feedback f
             JOIN Scheduled_Collection sc ON sc.collection_id = f.collection_id
             JOIN Collection_Request r ON r.request_id = sc.request_id
             JOIN Food_Listing l ON l.listing_id = r.listing_id
             WHERE l.provider_id = p.user_id) fb
WHERE (@q = N'' OR p.business_name LIKE N'%' + @q + N'%' ESCAPE '\')
  AND (@kind = '' OR p.business_type = @kind)
ORDER BY available_now DESC, p.business_name";
    private const string CountSql = @"
SELECT p.business_type, COUNT(*)
FROM Food_Provider p
JOIN User_Account u ON u.user_id = p.user_id AND u.account_status = 'Active'
WHERE (@q = N'' OR p.business_name LIKE N'%' + @q + N'%' ESCAPE '\')
GROUP BY p.business_type";
    private readonly Database _db;
    public ProvidersModel(Database db) => _db = db;
    [BindProperty(SupportsGet = true, Name = "q")]
    public string? Q { get; set; }
    [BindProperty(SupportsGet = true, Name = "type")]
    public string? Kind { get; set; }
    public IReadOnlyList<string> TypeOptions => Types;
    public List<ProviderRow> Providers { get; private set; } = new();
    public Dictionary<string, int> Counts { get; private set; } = new();
    public int Total { get; private set; }
    public void OnGet()
    {
        Q = CleanQuery(Q);
        Kind = Kind is not null && Types.Contains(Kind) ? Kind : null;
        var pattern = EscapeLike(Q ?? "");
        Providers = _db.Query(ListSql, r => new ProviderRow(
                r.GetString(0),
                r.GetString(1),
                r.IsDBNull(2) ? null : r.GetString(2),
                r.GetInt32(3),
                r.GetInt32(4),
                r.IsDBNull(5) ? null : r.GetDecimal(5),
                r.GetInt32(6)),
            new SqlParameter("@q", pattern),
            new SqlParameter("@kind", Kind ?? ""));
        var counts = _db.Query(CountSql, r => new TypeCount(r.GetString(0), r.GetInt32(1)),
            new SqlParameter("@q", pattern));
        Counts = counts.ToDictionary(c => c.Type, c => c.Count);
        Total = counts.Sum(c => c.Count);
    }
    private static string CleanQuery(string? value)
    {
        var text = value?.Trim() ?? "";
        return text.Length > 100 ? text[..100] : text;
    }
    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_").Replace("[", "\\[");
    public record ProviderRow(string Name, string Kind, string? Areas, int Available, int Completed,
        decimal? AvgRating, int RatingCount);
    public record TypeCount(string Type, int Count);
}