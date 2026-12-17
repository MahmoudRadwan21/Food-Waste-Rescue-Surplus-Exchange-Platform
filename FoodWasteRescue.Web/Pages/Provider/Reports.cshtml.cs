using System.Globalization;
using System.Security.Claims;
using System.Text;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Provider;

public class ReportsModel : PageModel
{
    public static readonly int[] Spans = { 3, 6, 12 };

    private readonly Database _db;

    public ReportsModel(Database db) => _db = db;

    [BindProperty(SupportsGet = true, Name = "months")]
    public int? MonthsParam { get; set; }

    public int Span => (MonthsParam is int v && Spans.Contains(v)) ? v : 6;

    public RequestTotals Requests { get; private set; } = new(0, 0, 0);
    public CollectionTotals Collections { get; private set; } = new(0, 0, null, 0);
    public KgTotals Kg { get; private set; } = new(0, 0);
    public double? MedianSeconds { get; private set; }
    public bool OtherUnits { get; private set; }
    public decimal Meals { get; private set; }
    public List<MonthRow> Months { get; private set; } = new();
    public List<OrganizationRow> Organizations { get; private set; } = new();
    public List<CategoryLine> Categories { get; private set; } = new();
    public FunnelTotals Funnel { get; private set; } = new(0, 0, 0, 0, 0, 0);
    public int[] Stars { get; private set; } = new int[6];
    public List<CommentRow> Comments { get; private set; } = new();

    public int StarTotal => Stars.Sum();

    public string? RescueRate => Funnel.Listed == 0 ? null : Percent(Funnel.Collected, Funnel.Listed);

    private int ProviderId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public string ResponseText => Duration(MedianSeconds);

    public string RatingText => Collections.AvgRating is null
        ? "No ratings yet"
        : Collections.AvgRating.Value.ToString("0.0", CultureInfo.InvariantCulture);

    public string KgText => Compact(Kg.Current);

    public string? KgTitle => KgText == Full(Kg.Current) ? null : Full(Kg.Current) + " kg";

    public Trend? ReceivedDelta => Delta(Requests.Received, Requests.PreviousReceived);

    public Trend? CompletedDelta => Delta(Collections.Completed, Collections.PreviousCompleted);

    public Trend? KgDelta => Delta(Kg.Current, Kg.Previous);

    public string? AcceptedShare => Requests.Received == 0
        ? null
        : Math.Round(100.0 * Requests.Accepted / Requests.Received, MidpointRounding.AwayFromZero)
            .ToString("0", CultureInfo.InvariantCulture) + "%";

    public bool HasActivity => Months.Any(m => m.Requests > 0 || m.Completed > 0);

    public int ChartTop
    {
        get
        {
            var peak = Months.Count == 0 ? 0 : Months.Max(m => Math.Max(m.Requests, m.Completed));
            return Math.Max(2, peak + peak % 2);
        }
    }

    public int[] ChartTicks => new[] { ChartTop, ChartTop / 2, 0 };

    public void OnGet()
    {
        Requests = _db.Query(RequestsSql,
            r => new RequestTotals(r.GetInt32(0), r.GetInt32(1), r.GetInt32(2)),
            Args()).First();

        MedianSeconds = _db.Query(MedianSql,
            r => r.IsDBNull(0) ? (double?)null : r.GetDouble(0),
            Args()).FirstOrDefault();

        Collections = _db.Query(CollectionsSql,
            r => new CollectionTotals(r.GetInt32(0), r.GetInt32(1), r.IsDBNull(2) ? null : r.GetDouble(2), r.GetInt32(3)),
            Args()).First();

        Kg = _db.Query(KgSql,
            r => new KgTotals(r.GetDecimal(0), r.GetDecimal(1)),
            Args()).First();

        Meals = _db.Query(MealsSql, r => r.GetDecimal(0), Args()).First();

        Funnel = _db.Query(FunnelSql,
            r => new FunnelTotals(r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3), r.GetInt32(4), r.GetInt32(5)),
            Args()).First();

        foreach (var row in _db.Query(StarsSql, r => new StarRow(r.GetInt32(0), r.GetInt32(1)), Args()))
        {
            if (row.Stars >= 1 && row.Stars <= 5) Stars[row.Stars] = row.Count;
        }

        Comments = _db.Query(CommentsSql,
            r => new CommentRow(r.GetString(0), r.GetInt32(1), r.GetString(2).Trim()),
            Args());

        Months = LoadMonths();

        Organizations = _db.Query(OrganizationsSql,
            r => new OrganizationRow(r.GetString(0), r.GetInt32(1)),
            Args());

        var rows = _db.Query(CategoriesSql,
            r => new CategoryRow(r.GetString(0), r.GetString(1), r.GetDecimal(2)),
            Args());

        OtherUnits = rows.Any(x => x.Unit != "kg");

        Categories = rows
            .GroupBy(x => x.Category)
            .Select(g => new CategoryLine(g.Key, string.Join(", ", g.Select(x => Qty(x.Quantity) + " " + x.Unit))))
            .ToList();
    }

    public IActionResult OnGetExport()
    {
        var sb = new StringBuilder();
        sb.AppendLine("Month,Requests received,Collections completed,Kg collected");
        foreach (var m in LoadMonths().OrderBy(x => x.Month))
        {
            var month = m.Month.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            sb.AppendLine(month + "," + m.Requests + "," + m.Completed + "," + Qty(m.Kg));
        }
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return File(bytes, "text/csv; charset=utf-8", "impact-report-last-" + Span + "-months.csv");
    }

    private List<MonthRow> LoadMonths() => _db.Query(MonthsSql,
        r => new MonthRow(r.GetDateTime(0), r.GetInt32(1), r.GetInt32(2), r.GetDecimal(3)),
        Args());

    private SqlParameter[] Args() => new[]
    {
        new SqlParameter("@p", ProviderId),
        new SqlParameter("@months", Span)
    };

    public Trend? Delta(decimal now, decimal before)
    {
        if (now == 0 && before == 0) return null;
        var diff = now - before;
        var basis = before == 0
            ? "None in the previous " + Span + " months"
            : "vs " + Compact(before) + " in the previous " + Span + " months";
        if (diff == 0) return new Trend("same", "No change", basis);
        var sign = diff > 0 ? "+" : "\u2212";
        var amount = sign + Compact(Math.Abs(diff));
        if (before == 0) return new Trend("up", amount + " new", basis);
        var pct = Math.Round(100.0 * (double)(Math.Abs(diff) / before), MidpointRounding.AwayFromZero)
            .ToString("0", CultureInfo.InvariantCulture);
        var dir = diff > 0 ? "up" : "down";
        if (before < 10) return new Trend(dir, amount, basis);
        return new Trend(dir, amount + " (" + sign + pct + "%)", basis);
    }

    public static string Height(int value, int top) =>
        value <= 0 ? "0" : Math.Max(2.0, 100.0 * value / top).ToString("0.##", CultureInfo.InvariantCulture);

    public static string Qty(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    public static string Full(decimal value) => value.ToString("#,##0.##", CultureInfo.InvariantCulture);

    public static string Compact(decimal value)
    {
        var abs = Math.Abs(value);
        if (abs >= 999950m) return (value / 1000000m).ToString("0.##", CultureInfo.InvariantCulture) + "M";
        if (abs >= 10000m) return (value / 1000m).ToString("0.#", CultureInfo.InvariantCulture) + "K";
        return Full(value);
    }

    public static string Percent(int part, int whole) =>
        Math.Round(100.0 * part / whole, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) + "%";

    public static string Share(int part, int whole) =>
        part <= 0 || whole <= 0 ? "0" : Math.Max(2.0, 100.0 * part / whole).ToString("0.##", CultureInfo.InvariantCulture);

    public string Spark(Func<MonthRow, decimal> pick)
    {
        var values = Months.OrderBy(m => m.Month).Select(pick).ToList();
        if (values.Count < 2 || values.All(v => v <= 0)) return string.Empty;
        var top = values.Max();
        var points = new List<string>();
        for (var i = 0; i < values.Count; i++)
        {
            var x = 100.0 * i / (values.Count - 1);
            var y = 26.0 - 24.0 * (double)(values[i] / top);
            points.Add(x.ToString("0.##", CultureInfo.InvariantCulture) + "," + y.ToString("0.##", CultureInfo.InvariantCulture));
        }
        var line = string.Join(" ", points);
        return "<svg class=\"rp-spark\" viewBox=\"0 0 100 28\" preserveAspectRatio=\"none\" aria-hidden=\"true\" focusable=\"false\"><polygon points=\"0,28 " + line + " 100,28\"/><polyline points=\"" + line + "\"/></svg>";
    }

    public static string Duration(double? seconds)
    {
        if (seconds is null) return "No data yet";
        var s = (long)Math.Round(seconds.Value);
        if (s < 60) return "Under a minute";
        var m = s / 60;
        if (m < 60) return m + " min";
        var h = m / 60;
        if (h < 24) return m % 60 == 0 ? h + " h" : h + " h " + (m % 60) + " min";
        var d = h / 24;
        return h % 24 == 0 ? d + " d" : d + " d " + (h % 24) + " h";
    }

    private const string Range = @"
DECLARE @from DATE = DATEADD(MONTH, 1 - @months, DATEFROMPARTS(YEAR(SYSDATETIME()), MONTH(SYSDATETIME()), 1));
DECLARE @prev DATE = DATEADD(MONTH, -@months, @from);
";

    private const string RequestsSql = Range + @"
SELECT ISNULL(SUM(CASE WHEN r.request_date >= @from THEN 1 ELSE 0 END), 0),
       ISNULL(SUM(CASE WHEN r.request_date >= @from AND r.request_status = 'Accepted' THEN 1 ELSE 0 END), 0),
       ISNULL(SUM(CASE WHEN r.request_date < @from THEN 1 ELSE 0 END), 0)
FROM Collection_Request r
JOIN Food_Listing l ON l.listing_id = r.listing_id
WHERE l.provider_id = @p AND r.request_date >= @prev";

    private const string MedianSql = Range + @"
SELECT TOP 1 PERCENTILE_CONT(0.5) WITHIN GROUP (ORDER BY t.secs) OVER ()
FROM (SELECT CAST(DATEDIFF(SECOND, r.request_date, d.decided_at) AS FLOAT) AS secs
      FROM Collection_Request r
      JOIN Food_Listing l ON l.listing_id = r.listing_id
      CROSS APPLY (SELECT MIN(g.changed_at) AS decided_at
                   FROM Request_Status_Log g
                   WHERE g.request_id = r.request_id AND g.new_status = 'Accepted') d
      WHERE l.provider_id = @p AND r.request_status = 'Accepted'
        AND r.request_date >= @from AND d.decided_at IS NOT NULL) t";

    private const string CollectionsSql = Range + @"
SELECT COUNT(DISTINCT CASE WHEN c.scheduled_time >= @from THEN c.collection_id END),
       COUNT(DISTINCT CASE WHEN c.scheduled_time < @from THEN c.collection_id END),
       AVG(CASE WHEN c.scheduled_time >= @from THEN CAST(f.rating AS FLOAT) END),
       COUNT(CASE WHEN c.scheduled_time >= @from THEN f.feedback_id END)
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
LEFT JOIN Collection_Feedback f ON f.collection_id = c.collection_id
WHERE l.provider_id = @p AND c.collection_status = 'Completed' AND c.scheduled_time >= @prev";

    private const string KgSql = Range + @"
SELECT ISNULL(SUM(CASE WHEN c.scheduled_time >= @from THEN i.quantity ELSE 0 END), 0),
       ISNULL(SUM(CASE WHEN c.scheduled_time < @from THEN i.quantity ELSE 0 END), 0)
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
JOIN Listing_Food_Item i ON i.listing_id = l.listing_id
WHERE l.provider_id = @p AND c.collection_status = 'Completed'
  AND i.unit = 'kg' AND c.scheduled_time >= @prev";

    private const string MealsSql = Range + @"
SELECT ISNULL(SUM(i.quantity), 0)
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
JOIN Listing_Food_Item i ON i.listing_id = l.listing_id
WHERE l.provider_id = @p AND c.collection_status = 'Completed'
  AND i.unit = 'meal' AND c.scheduled_time >= @from";

    private const string MonthsSql = @"
WITH m AS (
    SELECT DATEFROMPARTS(YEAR(SYSDATETIME()), MONTH(SYSDATETIME()), 1) AS month_start, 1 AS n
    UNION ALL
    SELECT DATEADD(MONTH, -1, month_start), n + 1 FROM m WHERE n < @months
)
SELECT m.month_start,
       (SELECT COUNT(*)
        FROM Collection_Request r
        JOIN Food_Listing l ON l.listing_id = r.listing_id
        WHERE l.provider_id = @p
          AND r.request_date >= m.month_start
          AND r.request_date < DATEADD(MONTH, 1, m.month_start)),
       (SELECT COUNT(*)
        FROM Scheduled_Collection c
        JOIN Collection_Request r ON r.request_id = c.request_id
        JOIN Food_Listing l ON l.listing_id = r.listing_id
        WHERE l.provider_id = @p AND c.collection_status = 'Completed'
          AND c.scheduled_time >= m.month_start
          AND c.scheduled_time < DATEADD(MONTH, 1, m.month_start)),
       (SELECT ISNULL(SUM(i.quantity), 0)
        FROM Scheduled_Collection c
        JOIN Collection_Request r ON r.request_id = c.request_id
        JOIN Food_Listing l ON l.listing_id = r.listing_id
        JOIN Listing_Food_Item i ON i.listing_id = l.listing_id
        WHERE l.provider_id = @p AND c.collection_status = 'Completed' AND i.unit = 'kg'
          AND c.scheduled_time >= m.month_start
          AND c.scheduled_time < DATEADD(MONTH, 1, m.month_start))
FROM m
ORDER BY m.month_start DESC";

    private const string OrganizationsSql = Range + @"
SELECT TOP 5 o.organization_name, COUNT(*) AS completed
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
JOIN Recipient_Organization o ON o.user_id = r.recipient_id
WHERE l.provider_id = @p AND c.collection_status = 'Completed' AND c.scheduled_time >= @from
GROUP BY o.user_id, o.organization_name
ORDER BY completed DESC, o.organization_name";

    private const string CategoriesSql = Range + @"
SELECT ISNULL(cat.category_name, N'Uncategorised'), i.unit, SUM(i.quantity)
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
JOIN Listing_Food_Item i ON i.listing_id = l.listing_id
LEFT JOIN Food_Category cat ON cat.category_id = i.category_id
WHERE l.provider_id = @p AND c.collection_status = 'Completed' AND c.scheduled_time >= @from
GROUP BY ISNULL(cat.category_name, N'Uncategorised'), i.unit
ORDER BY 1, 2";

    private const string FunnelSql = Range + @"
SELECT COUNT(*),
       ISNULL(SUM(x.requested), 0),
       ISNULL(SUM(x.accepted), 0),
       ISNULL(SUM(x.collected), 0),
       ISNULL(SUM(x.expired_unclaimed), 0),
       (SELECT COUNT(*)
        FROM Scheduled_Collection c
        JOIN Collection_Request r ON r.request_id = c.request_id
        JOIN Food_Listing l ON l.listing_id = r.listing_id
        WHERE l.provider_id = @p AND c.collection_status = 'Missed' AND c.scheduled_time >= @from)
FROM (SELECT CASE WHEN EXISTS (SELECT 1 FROM Collection_Request r WHERE r.listing_id = l.listing_id)
                  THEN 1 ELSE 0 END AS requested,
             CASE WHEN EXISTS (SELECT 1 FROM Collection_Request r
                               WHERE r.listing_id = l.listing_id AND r.request_status = 'Accepted')
                  THEN 1 ELSE 0 END AS accepted,
             CASE WHEN EXISTS (SELECT 1 FROM Collection_Request r
                               JOIN Scheduled_Collection c ON c.request_id = r.request_id
                               WHERE r.listing_id = l.listing_id AND c.collection_status = 'Completed')
                  THEN 1 ELSE 0 END AS collected,
             CASE WHEN (l.listing_status = 'Expired' OR (l.listing_status = 'Available' AND l.expiry_date < SYSDATETIME()))
                       AND NOT EXISTS (SELECT 1 FROM Collection_Request r
                                       WHERE r.listing_id = l.listing_id AND r.request_status = 'Accepted')
                  THEN 1 ELSE 0 END AS expired_unclaimed
      FROM Food_Listing l
      WHERE l.provider_id = @p AND l.created_at >= @from AND l.listing_status <> 'Removed') x";

    private const string StarsSql = Range + @"
SELECT CAST(f.rating AS INT), COUNT(*)
FROM Collection_Feedback f
JOIN Scheduled_Collection c ON c.collection_id = f.collection_id
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
WHERE l.provider_id = @p AND c.collection_status = 'Completed' AND c.scheduled_time >= @from
GROUP BY CAST(f.rating AS INT)";

    private const string CommentsSql = Range + @"
SELECT TOP 3 o.organization_name, CAST(f.rating AS INT), f.comment
FROM Collection_Feedback f
JOIN Scheduled_Collection c ON c.collection_id = f.collection_id
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
JOIN Recipient_Organization o ON o.user_id = r.recipient_id
WHERE l.provider_id = @p AND c.collection_status = 'Completed' AND c.scheduled_time >= @from
  AND f.comment IS NOT NULL AND LEN(f.comment) > 0
ORDER BY f.feedback_date DESC, f.feedback_id DESC";

    public record RequestTotals(int Received, int Accepted, int PreviousReceived);
    public record CollectionTotals(int Completed, int PreviousCompleted, double? AvgRating, int RatingCount);
    public record KgTotals(decimal Current, decimal Previous);
    public record MonthRow(DateTime Month, int Requests, int Completed, decimal Kg)
    {
        public string Label => Month.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
        public string ShortLabel => Month.ToString("MMM", CultureInfo.InvariantCulture);
        public bool IsCurrent => Month.Year == DateTime.Now.Year && Month.Month == DateTime.Now.Month;
    }
    public record OrganizationRow(string Name, int Completed);
    public record CategoryRow(string Category, string Unit, decimal Quantity);
    public record CategoryLine(string Category, string Amounts);
    public record FunnelTotals(int Listed, int Requested, int Accepted, int Collected, int Expired, int Missed);
    public record StarRow(int Stars, int Count);
    public record CommentRow(string Organization, int Rating, string Text);
    public record Trend(string Direction, string Text, string Basis);
}
