using System.Data;
using System.Security.Claims;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Recipient;

public class ReportsModel : PageModel
{
    private readonly Database _db;
    public ReportsModel(Database db) => _db = db;

    [BindProperty(SupportsGet = true)] public DateTime? From { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? To { get; set; }

    public int Sent => Pending + Accepted + Rejected + Cancelled;
    public int Pending { get; private set; }
    public int Accepted { get; private set; }
    public int Rejected { get; private set; }
    public int Cancelled { get; private set; }
    public int Completed { get; private set; }
    public double AcceptRate => Sent == 0 ? 0 : Math.Round(Accepted * 100.0 / Sent);
    public double? AvgRating { get; private set; }
    public int RatingCount { get; private set; }
    public decimal Kg => Units.FirstOrDefault(u => u.Unit == "kg").Total;
    public List<(string Unit, decimal Total)> Units { get; private set; } = new();
    public List<ProviderRow> Providers { get; private set; } = new();

    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private const string Range = "r.request_date >= @from AND r.request_date < DATEADD(DAY, 1, @to)";

    private SqlParameter[] P() => new[]
    {
        new SqlParameter("@me", UserId),
        new SqlParameter("@from", SqlDbType.DateTime2) { Value = From?.Date ?? new DateTime(2000, 1, 1) },
        new SqlParameter("@to", SqlDbType.DateTime2) { Value = To?.Date ?? new DateTime(2100, 1, 1) }
    };

    public void OnGet()
    {
        foreach (var (status, n) in _db.Query(
            $"SELECT r.request_status, COUNT(*) FROM Collection_Request r WHERE r.recipient_id = @me AND {Range} GROUP BY r.request_status",
            r => (r.GetString(0), r.GetInt32(1)), P()))
        {
            switch (status)
            {
                case "Pending": Pending = n; break;
                case "Accepted": Accepted = n; break;
                case "Rejected": Rejected = n; break;
                case "Cancelled": Cancelled = n; break;
            }
        }

        Completed = _db.Scalar<int>($@"
SELECT COUNT(*) FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
WHERE r.recipient_id = @me AND c.collection_status = 'Completed' AND {Range}", P());

        Units = _db.Query($@"
SELECT i.unit, SUM(i.quantity)
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Listing_Food_Item i ON i.listing_id = r.listing_id
WHERE r.recipient_id = @me AND c.collection_status = 'Completed' AND {Range}
GROUP BY i.unit ORDER BY SUM(i.quantity) DESC",
            r => (r.GetString(0), Convert.ToDecimal(r.GetValue(1))), P());

        Providers = _db.Query($@"
SELECT p.business_name,
       COUNT(*) AS sent,
       SUM(CASE WHEN r.request_status = 'Accepted' THEN 1 ELSE 0 END) AS accepted,
       SUM(CASE WHEN c.collection_status = 'Completed' THEN 1 ELSE 0 END) AS completed,
       ISNULL(SUM(CASE WHEN c.collection_status = 'Completed' THEN k.kg ELSE 0 END), 0) AS kg
FROM Collection_Request r
JOIN Food_Listing l ON l.listing_id = r.listing_id
JOIN Food_Provider p ON p.user_id = l.provider_id
LEFT JOIN Scheduled_Collection c ON c.request_id = r.request_id
OUTER APPLY (SELECT SUM(i.quantity) AS kg FROM Listing_Food_Item i
             WHERE i.listing_id = l.listing_id AND i.unit = 'kg') k
WHERE r.recipient_id = @me AND {Range}
GROUP BY p.user_id, p.business_name
ORDER BY completed DESC, accepted DESC, sent DESC, p.business_name",
            r => new ProviderRow(r.GetString(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3),
                Convert.ToDecimal(r.GetValue(4))), P());

        var rating = _db.Query($@"
SELECT AVG(CAST(f.rating AS FLOAT)), COUNT(*)
FROM Collection_Feedback f
JOIN Scheduled_Collection c ON c.collection_id = f.collection_id
JOIN Collection_Request r ON r.request_id = c.request_id
WHERE r.recipient_id = @me AND {Range}",
            r => (r.IsDBNull(0) ? (double?)null : r.GetDouble(0), r.GetInt32(1)), P()).First();
        AvgRating = rating.Item1;
        RatingCount = rating.Item2;
    }

    public double Pct(int n) => Sent == 0 ? 0 : Math.Round(n * 100.0 / Sent);

    public record ProviderRow(string Name, int Sent, int Accepted, int Completed, decimal Kg);
}
