using System.Data;
using System.Globalization;
using System.Security.Claims;
using System.Text;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Recipient;

public class ReportsModel : PageModel
{
    // Column names that were not visible in the files shared so far. If your schema uses other
    // names, change them here only (the queries that use them fail soft: that card just stays empty).
    private const string CategoryColumn = "category";   // Listing_Food_Item.category
    private const string CommentColumn = "comment";     // Collection_Feedback.comment

    private readonly Database _db;
    public ReportsModel(Database db) => _db = db;

    [BindProperty(SupportsGet = true)] public DateTime? From { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? To { get; set; }
    /// <summary>Timeframe tab: 3, 6 or 12 months (used when From/To are not given).</summary>
    [BindProperty(SupportsGet = true)] public int Months { get; set; } = 6;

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

    // ---- new, for the redesigned page ----
    public bool Custom { get; private set; }
    public bool HasPrev { get; private set; }
    public Snapshot Prev { get; private set; } = new(0, 0, 0, 0m, null);
    public Snapshot Now => new(Sent, Accepted, Completed, Kg, AvgRating);
    public List<MonthRow> MonthRows { get; private set; } = new();
    /// <summary>Index 1..5 = number of ratings with that many stars.</summary>
    public int[] StarCounts { get; private set; } = new int[6];
    public List<FeedbackRow> Feedback { get; private set; } = new();
    public List<CategoryRow> Categories { get; private set; } = new();

    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private const string Range = "r.request_date >= @from AND r.request_date < DATEADD(DAY, 1, @to)";

    private SqlParameter[] P() => PR(From?.Date ?? new DateTime(2000, 1, 1), To?.Date ?? new DateTime(2100, 1, 1));

    private SqlParameter[] PR(DateTime from, DateTime to) => new[]
    {
        new SqlParameter("@me", UserId),
        new SqlParameter("@from", SqlDbType.DateTime2) { Value = from },
        new SqlParameter("@to", SqlDbType.DateTime2) { Value = to }
    };

    public void OnGet() => Load();

    public IActionResult OnGetCsv()
    {
        Load();
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        static string Q(string? s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
        string Num(decimal v) => v.ToString("0.##", inv);

        sb.AppendLine("My report");
        sb.AppendLine($"Period,{From:yyyy-MM-dd},{To:yyyy-MM-dd}");
        sb.AppendLine();
        sb.AppendLine("Summary,Value");
        sb.AppendLine($"Requests sent,{Sent}");
        sb.AppendLine($"Accepted,{Accepted}");
        sb.AppendLine($"Rejected,{Rejected}");
        sb.AppendLine($"Cancelled,{Cancelled}");
        sb.AppendLine($"Pending,{Pending}");
        sb.AppendLine($"Collected pickups,{Completed}");
        sb.AppendLine($"Accept rate %,{AcceptRate.ToString("0", inv)}");
        sb.AppendLine($"Average rating,{(AvgRating is double a ? a.ToString("0.0", inv) : "")}");
        sb.AppendLine($"Ratings given,{RatingCount}");
        foreach (var (unit, total) in Units) sb.AppendLine($"Collected ({unit}),{Num(total)}");
        sb.AppendLine();
        sb.AppendLine("Month,Requests,Accepted,Collected,Kg");
        foreach (var m in MonthRows)
            sb.AppendLine($"{m.Month:yyyy-MM},{m.Requests},{m.Accepted},{m.Collected},{Num(m.Kg)}");
        sb.AppendLine();
        sb.AppendLine("Provider,Requests,Accepted,Collected");
        foreach (var p in Providers) sb.AppendLine($"{Q(p.Name)},{p.Sent},{p.Accepted},{p.Completed}");
        sb.AppendLine();
        sb.AppendLine("Category,Collected");
        foreach (var c in Categories) sb.AppendLine($"{Q(c.Category)},{Q(c.Summary)}");

        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return File(bytes, "text/csv; charset=utf-8",
            $"my-report-{From:yyyyMMdd}-{To:yyyyMMdd}.csv");
    }

    private void Load()
    {
        if (From is null && To is null)
        {
            Months = Months is 3 or 6 or 12 ? Months : 6;
            var today = DateTime.Today;
            To = today;
            From = new DateTime(today.Year, today.Month, 1).AddMonths(-(Months - 1));
            HasPrev = true;
        }
        else
        {
            Custom = true;
        }

        // ---- existing logic (unchanged) ----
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

        // ---- additions for the redesigned page ----
        if (HasPrev)
            Prev = LoadSnapshot(From!.Value.AddMonths(-Months), From.Value.AddDays(-1));
        LoadMonths();
        LoadStars();
        LoadFeedback();
        LoadCategories();
    }

    private Snapshot LoadSnapshot(DateTime from, DateTime to)
    {
        var c = _db.Query($@"
SELECT COUNT(DISTINCT r.request_id),
       COUNT(DISTINCT CASE WHEN r.request_status = 'Accepted' THEN r.request_id END),
       COUNT(DISTINCT CASE WHEN s.collection_status = 'Completed' THEN s.collection_id END)
FROM Collection_Request r
LEFT JOIN Scheduled_Collection s ON s.request_id = r.request_id
WHERE r.recipient_id = @me AND {Range}",
            r => (r.GetInt32(0), r.GetInt32(1), r.GetInt32(2)), PR(from, to)).First();

        var kg = _db.Query($@"
SELECT ISNULL(SUM(i.quantity), 0)
FROM Scheduled_Collection s
JOIN Collection_Request r ON r.request_id = s.request_id
JOIN Listing_Food_Item i ON i.listing_id = r.listing_id
WHERE r.recipient_id = @me AND s.collection_status = 'Completed' AND i.unit = 'kg' AND {Range}",
            r => Convert.ToDecimal(r.GetValue(0)), PR(from, to)).First();

        var avg = _db.Query($@"
SELECT AVG(CAST(f.rating AS FLOAT))
FROM Collection_Feedback f
JOIN Scheduled_Collection s ON s.collection_id = f.collection_id
JOIN Collection_Request r ON r.request_id = s.request_id
WHERE r.recipient_id = @me AND {Range}",
            r => r.IsDBNull(0) ? (double?)null : r.GetDouble(0), PR(from, to)).First();

        return new Snapshot(c.Item1, c.Item2, c.Item3, kg, avg);
    }

    private void LoadMonths()
    {
        var endRef = To ?? DateTime.Today;
        var end = new DateTime(endRef.Year, endRef.Month, 1);
        var start = From is null ? end.AddMonths(-11) : new DateTime(From.Value.Year, From.Value.Month, 1);
        if (start > end) start = end;
        if ((end.Year * 12 + end.Month) - (start.Year * 12 + start.Month) > 23) start = end.AddMonths(-23);

        var counts = _db.Query($@"
SELECT YEAR(r.request_date), MONTH(r.request_date),
       COUNT(DISTINCT r.request_id),
       COUNT(DISTINCT CASE WHEN r.request_status = 'Accepted' THEN r.request_id END),
       COUNT(DISTINCT CASE WHEN c.collection_status = 'Completed' THEN c.collection_id END)
FROM Collection_Request r
LEFT JOIN Scheduled_Collection c ON c.request_id = r.request_id
WHERE r.recipient_id = @me AND {Range}
GROUP BY YEAR(r.request_date), MONTH(r.request_date)",
            r => (Y: r.GetInt32(0), M: r.GetInt32(1), Req: r.GetInt32(2), Acc: r.GetInt32(3), Done: r.GetInt32(4)), P())
            .ToDictionary(x => x.Y * 100 + x.M);

        var kg = _db.Query($@"
SELECT YEAR(r.request_date), MONTH(r.request_date), SUM(i.quantity)
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Listing_Food_Item i ON i.listing_id = r.listing_id
WHERE r.recipient_id = @me AND c.collection_status = 'Completed' AND i.unit = 'kg' AND {Range}
GROUP BY YEAR(r.request_date), MONTH(r.request_date)",
            r => (Key: r.GetInt32(0) * 100 + r.GetInt32(1), Kg: Convert.ToDecimal(r.GetValue(2))), P())
            .ToDictionary(x => x.Key, x => x.Kg);

        var rate = _db.Query($@"
SELECT YEAR(r.request_date), MONTH(r.request_date), AVG(CAST(f.rating AS FLOAT))
FROM Collection_Feedback f
JOIN Scheduled_Collection c ON c.collection_id = f.collection_id
JOIN Collection_Request r ON r.request_id = c.request_id
WHERE r.recipient_id = @me AND {Range}
GROUP BY YEAR(r.request_date), MONTH(r.request_date)",
            r => (Key: r.GetInt32(0) * 100 + r.GetInt32(1), Avg: r.IsDBNull(2) ? (double?)null : r.GetDouble(2)), P())
            .ToDictionary(x => x.Key, x => x.Avg);

        MonthRows = new List<MonthRow>();
        for (var d = start; d <= end; d = d.AddMonths(1))
        {
            var key = d.Year * 100 + d.Month;
            counts.TryGetValue(key, out var c);
            MonthRows.Add(new MonthRow(d, c.Req, c.Acc, c.Done,
                kg.GetValueOrDefault(key), rate.GetValueOrDefault(key)));
        }
    }

    private void LoadStars()
    {
        StarCounts = new int[6];
        foreach (var (stars, n) in _db.Query($@"
SELECT f.rating, COUNT(*)
FROM Collection_Feedback f
JOIN Scheduled_Collection c ON c.collection_id = f.collection_id
JOIN Collection_Request r ON r.request_id = c.request_id
WHERE r.recipient_id = @me AND {Range}
GROUP BY f.rating",
            r => (Convert.ToInt32(r.GetValue(0)), r.GetInt32(1)), P()))
        {
            if (stars is >= 1 and <= 5) StarCounts[stars] += n;
        }
    }

    private void LoadFeedback()
    {
        try
        {
            Feedback = _db.Query($@"
SELECT TOP 5 f.rating, f.{CommentColumn}, p.business_name
FROM Collection_Feedback f
JOIN Scheduled_Collection c ON c.collection_id = f.collection_id
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
JOIN Food_Provider p ON p.user_id = l.provider_id
WHERE r.recipient_id = @me AND {Range}
  AND f.{CommentColumn} IS NOT NULL AND LTRIM(RTRIM(f.{CommentColumn})) <> N''
ORDER BY f.collection_id DESC",
                r => new FeedbackRow(Convert.ToInt32(r.GetValue(0)), r.GetString(1), r.GetString(2)), P());
        }
        catch (SqlException)
        {
            Feedback = new List<FeedbackRow>();
        }
    }

    private void LoadCategories()
    {
        try
        {
            var rows = _db.Query($@"
SELECT ISNULL(i.{CategoryColumn}, N'Other'), i.unit, SUM(i.quantity)
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Listing_Food_Item i ON i.listing_id = r.listing_id
WHERE r.recipient_id = @me AND c.collection_status = 'Completed' AND {Range}
GROUP BY i.{CategoryColumn}, i.unit",
                r => (Cat: r.GetString(0), Unit: r.GetString(1), Total: Convert.ToDecimal(r.GetValue(2))), P());

            Categories = rows
                .GroupBy(x => x.Cat)
                .Select(g =>
                {
                    var totals = g.OrderBy(x => x.Unit, StringComparer.OrdinalIgnoreCase)
                                  .Select(x => (x.Unit, x.Total)).ToList();
                    var summary = string.Join(", ", totals.Select(t =>
                        t.Total.ToString("0.##", CultureInfo.InvariantCulture) + " " + t.Unit));
                    return new CategoryRow(g.Key, totals, summary, g.Sum(x => x.Total));
                })
                .OrderByDescending(c => c.Weight).ThenBy(c => c.Category)
                .ToList();
        }
        catch (SqlException)
        {
            Categories = new List<CategoryRow>();
        }
    }

    public double Pct(int n) => Sent == 0 ? 0 : Math.Round(n * 100.0 / Sent);

    public record ProviderRow(string Name, int Sent, int Accepted, int Completed, decimal Kg);
    public record Snapshot(int Sent, int Accepted, int Completed, decimal Kg, double? Rating);
    public record MonthRow(DateTime Month, int Requests, int Accepted, int Collected, decimal Kg, double? Rating);
    public record FeedbackRow(int Rating, string Comment, string Provider);
    public record CategoryRow(string Category, List<(string Unit, decimal Total)> Totals, string Summary, decimal Weight);
}
