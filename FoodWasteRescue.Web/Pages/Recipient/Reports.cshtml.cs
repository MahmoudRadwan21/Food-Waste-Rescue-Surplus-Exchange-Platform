using System.Data;
using System.Globalization;
using System.Net;
using System.Security.Claims;
using System.Text;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Recipient;

public class ReportsModel : PageModel
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly Database _db;
    public ReportsModel(Database db) => _db = db;

    [BindProperty(SupportsGet = true)] public DateTime? From { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? To { get; set; }
    [BindProperty(SupportsGet = true)] public int Months { get; set; } = 6;

    public bool Custom { get; private set; }
    public bool HasPrev { get; private set; }

    public PeriodTotals Period { get; private set; } = new(0, 0, 0, 0, 0, 0, 0, 0m, 0m, 0m, null, 0);
    public PeriodTotals Prev { get; private set; } = new(0, 0, 0, 0, 0, 0, 0, 0m, 0m, 0m, null, 0);

    public int Sent => Period.Sent;
    public int Pending => Period.Pending;
    public int Accepted => Period.Accepted;
    public int Rejected => Period.Rejected;
    public int Cancelled => Period.Cancelled;
    public int Completed => Period.Completed;
    public double AcceptRate => Sent == 0 ? 0 : Math.Round(Accepted * 100.0 / Sent);
    public double PickupRate => Accepted == 0 ? 0 : Math.Round(Completed * 100.0 / Accepted);
    public double? AvgRating => Period.AvgRating;
    public int RatingCount => Period.RatingCount;

    public List<(string Unit, decimal Total)> Units { get; private set; } = new();
    public List<OtherUnitSummary> OtherUnits { get; private set; } = new();
    public List<MonthRow> MonthRows { get; private set; } = new();
    public List<ProviderRow> Providers { get; private set; } = new();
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
        var sb = new StringBuilder();
        static string Q(string? s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";

        sb.AppendLine("My report");
        sb.AppendLine($"Period,{From:yyyy-MM-dd},{To:yyyy-MM-dd}");
        sb.AppendLine();
        sb.AppendLine("Summary,Value");
        sb.AppendLine($"Requests sent,{Sent}");
        sb.AppendLine($"Accepted,{Accepted}");
        sb.AppendLine($"Pending,{Pending}");
        sb.AppendLine($"Rejected,{Rejected}");
        sb.AppendLine($"Cancelled,{Cancelled}");
        sb.AppendLine($"Completed pickups,{Completed}");
        sb.AppendLine($"Accept rate %,{AcceptRate.ToString("0", Inv)}");
        sb.AppendLine($"Meals collected,{Qty(Period.Meals)}");
        sb.AppendLine($"Food rescued (kg),{Qty(Period.Kg)}");
        sb.AppendLine($"Providers worked with,{Period.ProvidersCompleted}");
        sb.AppendLine($"Average rating,{(AvgRating is double a ? a.ToString("0.0", Inv) : "")}");
        sb.AppendLine($"Ratings given,{RatingCount}");
        foreach (var u in OtherUnits)
            sb.AppendLine($"Collected ({UnitHeading(u.Unit)}),{Qty(u.Quantity)}");

        sb.AppendLine();
        sb.AppendLine("Month,Requests,Accepted,Completed,Meals,Kg,Other units");
        foreach (var m in MonthRows)
        {
            var otherTxt = m.OtherUnits.Count == 0
                ? ""
                : string.Join("; ", m.OtherUnits.OrderByDescending(x => x.Value).Select(x => FormatUnit(x.Key, x.Value)));
            sb.AppendLine($"{m.Month:yyyy-MM},{m.Requests},{m.Accepted},{m.Collected},{Qty(m.Meals)},{Qty(m.Kg)},{Q(otherTxt)}");
        }

        sb.AppendLine();
        sb.AppendLine("Provider,Requests,Accepted,Completed");
        foreach (var p in Providers)
            sb.AppendLine($"{Q(p.Name)},{p.Sent},{p.Accepted},{p.Completed}");

        sb.AppendLine();
        sb.AppendLine("Category,Collected");
        foreach (var c in Categories)
            sb.AppendLine($"{Q(c.Category)},{Q(c.Summary)}");

        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return File(bytes, "text/csv; charset=utf-8", $"my-report-{From:yyyyMMdd}-{To:yyyyMMdd}.csv");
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

        var (curTotals, curUnits) = LoadPeriod(From!.Value, To!.Value);
        Period = curTotals;
        Units = curUnits;

        var prevUnitMap = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        if (HasPrev)
        {
            var (prevTotals, prevUnits) = LoadPeriod(From!.Value.AddMonths(-Months), From.Value.AddDays(-1));
            Prev = prevTotals;
            foreach (var (u, q) in prevUnits)
                prevUnitMap[u] = q;
        }

        OtherUnits = curUnits
            .Where(x => !IsMeals(x.Unit) && !IsKg(x.Unit) && x.Total > 0)
            .Select(x => new OtherUnitSummary(x.Unit, x.Total, prevUnitMap.GetValueOrDefault(x.Unit)))
            .ToList();

        LoadMonths();
        LoadProviders();
        LoadStars();
        LoadFeedback();
        LoadCategories();
    }

    private (PeriodTotals Totals, List<(string Unit, decimal Total)> Units) LoadPeriod(DateTime from, DateTime to)
    {
        int pending = 0, accepted = 0, rejected = 0, cancelled = 0;
        foreach (var (status, n) in _db.Query(
            $"SELECT r.request_status, COUNT(*) FROM Collection_Request r WHERE r.recipient_id = @me AND {Range} GROUP BY r.request_status",
            r => (r.GetString(0), r.GetInt32(1)), PR(from, to)))
        {
            switch (status)
            {
                case "Pending": pending = n; break;
                case "Accepted": accepted = n; break;
                case "Rejected": rejected = n; break;
                case "Cancelled": cancelled = n; break;
            }
        }

        var completed = _db.Scalar<int>($@"
SELECT COUNT(DISTINCT c.collection_id)
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
WHERE r.recipient_id = @me AND c.collection_status = 'Completed' AND {Range}", PR(from, to));

        var prov = _db.Query($@"
SELECT COUNT(DISTINCT l.provider_id),
       COUNT(DISTINCT CASE WHEN c.collection_status = 'Completed' THEN l.provider_id END)
FROM Collection_Request r
JOIN Food_Listing l ON l.listing_id = r.listing_id
LEFT JOIN Scheduled_Collection c ON c.request_id = r.request_id
WHERE r.recipient_id = @me AND {Range}",
            r => (Req: r.GetInt32(0), Done: r.GetInt32(1)), PR(from, to)).First();

        var rawUnits = _db.Query($@"
SELECT LOWER(LTRIM(RTRIM(i.unit))), SUM(i.quantity)
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Listing_Food_Item i ON i.listing_id = r.listing_id
WHERE r.recipient_id = @me AND c.collection_status = 'Completed' AND {Range}
GROUP BY LOWER(LTRIM(RTRIM(i.unit)))",
            r => (Unit: NormalizeUnit(r.GetString(0)), Total: Convert.ToDecimal(r.GetValue(1))), PR(from, to));

        var mergedUnits = rawUnits
            .GroupBy(x => x.Unit, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Unit: g.Key, Total: g.Sum(x => x.Total)))
            .OrderByDescending(x => x.Total)
            .ToList();

        var meals = mergedUnits.Where(x => IsMeals(x.Unit)).Sum(x => x.Total);
        var kg = mergedUnits.Where(x => IsKg(x.Unit)).Sum(x => x.Total);
        var other = mergedUnits.Where(x => !IsMeals(x.Unit) && !IsKg(x.Unit)).Sum(x => x.Total);

        var rating = _db.Query($@"
SELECT AVG(CAST(f.rating AS FLOAT)), COUNT(*)
FROM Collection_Feedback f
JOIN Scheduled_Collection c ON c.collection_id = f.collection_id
JOIN Collection_Request r ON r.request_id = c.request_id
WHERE r.recipient_id = @me AND {Range}",
            r => (Avg: r.IsDBNull(0) ? (double?)null : r.GetDouble(0), Count: r.GetInt32(1)), PR(from, to)).First();

        var totals = new PeriodTotals(
            pending, accepted, rejected, cancelled,
            completed, prov.Req, prov.Done,
            meals, kg, other,
            rating.Avg, rating.Count);

        return (totals, mergedUnits);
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
       COUNT(DISTINCT CASE WHEN c.collection_status = 'Completed' THEN c.collection_id END),
       COUNT(DISTINCT CASE WHEN c.collection_status = 'Completed' THEN l.provider_id END)
FROM Collection_Request r
JOIN Food_Listing l ON l.listing_id = r.listing_id
LEFT JOIN Scheduled_Collection c ON c.request_id = r.request_id
WHERE r.recipient_id = @me AND {Range}
GROUP BY YEAR(r.request_date), MONTH(r.request_date)",
            r => (Key: r.GetInt32(0) * 100 + r.GetInt32(1), Req: r.GetInt32(2), Acc: r.GetInt32(3), Done: r.GetInt32(4), Prov: r.GetInt32(5)), P())
            .ToDictionary(x => x.Key);

        var unitRows = _db.Query($@"
SELECT YEAR(r.request_date), MONTH(r.request_date), LOWER(LTRIM(RTRIM(i.unit))), SUM(i.quantity)
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Listing_Food_Item i ON i.listing_id = r.listing_id
WHERE r.recipient_id = @me AND c.collection_status = 'Completed' AND {Range}
GROUP BY YEAR(r.request_date), MONTH(r.request_date), LOWER(LTRIM(RTRIM(i.unit)))",
            r => (Key: r.GetInt32(0) * 100 + r.GetInt32(1), Unit: NormalizeUnit(r.GetString(2)), Total: Convert.ToDecimal(r.GetValue(3))), P());

        var mealsByMonth = new Dictionary<int, decimal>();
        var kgByMonth = new Dictionary<int, decimal>();
        var otherByMonth = new Dictionary<int, Dictionary<string, decimal>>();

        foreach (var row in unitRows)
        {
            if (IsMeals(row.Unit))
            {
                mealsByMonth[row.Key] = mealsByMonth.GetValueOrDefault(row.Key) + row.Total;
            }
            else if (IsKg(row.Unit))
            {
                kgByMonth[row.Key] = kgByMonth.GetValueOrDefault(row.Key) + row.Total;
            }
            else if (row.Total > 0)
            {
                if (!otherByMonth.TryGetValue(row.Key, out var dict))
                {
                    dict = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
                    otherByMonth[row.Key] = dict;
                }
                dict[row.Unit] = dict.GetValueOrDefault(row.Unit) + row.Total;
            }
        }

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
            var others = otherByMonth.TryGetValue(key, out var od)
                ? od
                : new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            MonthRows.Add(new MonthRow(
                d,
                c.Req,
                c.Acc,
                c.Done,
                c.Prov,
                mealsByMonth.GetValueOrDefault(key),
                kgByMonth.GetValueOrDefault(key),
                others,
                rate.GetValueOrDefault(key)));
        }
    }

    private void LoadProviders()
    {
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
             WHERE i.listing_id = l.listing_id AND LOWER(LTRIM(RTRIM(i.unit))) = 'kg') k
WHERE r.recipient_id = @me AND {Range}
GROUP BY p.user_id, p.business_name
ORDER BY completed DESC, accepted DESC, sent DESC, p.business_name",
            r => new ProviderRow(r.GetString(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3),
                Convert.ToDecimal(r.GetValue(4))), P());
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
            var col = _db.Query(
                @"SELECT CASE
                    WHEN COL_LENGTH('Collection_Feedback', 'comments') IS NOT NULL THEN 'comments'
                    WHEN COL_LENGTH('Collection_Feedback', 'comment') IS NOT NULL THEN 'comment'
                    ELSE ''
                  END",
                r => r.GetString(0)).FirstOrDefault() ?? "";

            if (string.IsNullOrEmpty(col))
            {
                Feedback = new List<FeedbackRow>();
                return;
            }

            Feedback = _db.Query($@"
SELECT TOP 5 f.rating, f.{col}, p.business_name
FROM Collection_Feedback f
JOIN Scheduled_Collection c ON c.collection_id = f.collection_id
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
JOIN Food_Provider p ON p.user_id = l.provider_id
WHERE r.recipient_id = @me AND {Range}
  AND f.{col} IS NOT NULL AND LTRIM(RTRIM(f.{col})) <> N''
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
            var mode = _db.Query(
                @"SELECT CASE
                    WHEN OBJECT_ID('Food_Category') IS NOT NULL AND COL_LENGTH('Listing_Food_Item', 'category_id') IS NOT NULL AND COL_LENGTH('Food_Category', 'category_name') IS NOT NULL THEN 'fc_catname'
                    WHEN OBJECT_ID('Food_Category') IS NOT NULL AND COL_LENGTH('Listing_Food_Item', 'category_id') IS NOT NULL AND COL_LENGTH('Food_Category', 'name') IS NOT NULL THEN 'fc_name'
                    WHEN COL_LENGTH('Listing_Food_Item', 'category') IS NOT NULL THEN 'inline'
                    ELSE ''
                  END",
                r => r.GetString(0)).FirstOrDefault() ?? "";

            if (string.IsNullOrEmpty(mode))
            {
                Categories = new List<CategoryRow>();
                return;
            }

            string sql = mode switch
            {
                "fc_catname" => $@"
SELECT ISNULL(fc.category_name, N'Other'), LOWER(LTRIM(RTRIM(i.unit))), SUM(i.quantity)
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Listing_Food_Item i ON i.listing_id = r.listing_id
LEFT JOIN Food_Category fc ON fc.category_id = i.category_id
WHERE r.recipient_id = @me AND c.collection_status = 'Completed' AND {Range}
GROUP BY ISNULL(fc.category_name, N'Other'), LOWER(LTRIM(RTRIM(i.unit)))",
                "fc_name" => $@"
SELECT ISNULL(fc.name, N'Other'), LOWER(LTRIM(RTRIM(i.unit))), SUM(i.quantity)
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Listing_Food_Item i ON i.listing_id = r.listing_id
LEFT JOIN Food_Category fc ON fc.category_id = i.category_id
WHERE r.recipient_id = @me AND c.collection_status = 'Completed' AND {Range}
GROUP BY ISNULL(fc.name, N'Other'), LOWER(LTRIM(RTRIM(i.unit)))",
                _ => $@"
SELECT ISNULL(i.category, N'Other'), LOWER(LTRIM(RTRIM(i.unit))), SUM(i.quantity)
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Listing_Food_Item i ON i.listing_id = r.listing_id
WHERE r.recipient_id = @me AND c.collection_status = 'Completed' AND {Range}
GROUP BY ISNULL(i.category, N'Other'), LOWER(LTRIM(RTRIM(i.unit)))"
            };

            var rows = _db.Query(
                sql,
                r => (Cat: r.GetString(0), Unit: NormalizeUnit(r.GetString(1)), Total: Convert.ToDecimal(r.GetValue(2))),
                P());

            Categories = rows
                .GroupBy(x => x.Cat)
                .Select(g =>
                {
                    var totals = g
                        .GroupBy(x => x.Unit, StringComparer.OrdinalIgnoreCase)
                        .Select(ug => (Unit: ug.Key, Total: ug.Sum(x => x.Total)))
                        .OrderBy(x => x.Unit, StringComparer.OrdinalIgnoreCase)
                        .ToList();
                    var summary = string.Join(", ", totals.Select(t => FormatUnit(t.Unit, t.Total)));
                    return new CategoryRow(g.Key, totals, summary, totals.Sum(x => x.Total));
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

    public static string Qty(decimal v) => v.ToString("0.##", Inv);

    public static string Compact(decimal v)
    {
        if (Math.Abs(v) >= 1_000_000m) return (v / 1_000_000m).ToString("0.#", Inv) + "M";
        if (Math.Abs(v) >= 10_000m) return (v / 1_000m).ToString("0.#", Inv) + "k";
        return v.ToString("#,0.##", Inv);
    }

    private static string NormalizeUnit(string raw)
    {
        var u = (raw ?? "").Trim().ToLowerInvariant();
        return u switch
        {
            "meal" or "meals" => "meals",
            "kg" or "kgs" or "kilogram" or "kilograms" => "kg",
            "piece" or "pieces" or "pcs" => "pieces",
            "box" or "boxes" => "boxes",
            "pack" or "packs" => "packs",
            "bottle" or "bottles" => "bottles",
            "loaf" or "loaves" => "loaves",
            "portion" or "portions" => "portions",
            "tray" or "trays" => "trays",
            "bag" or "bags" => "bags",
            "crate" or "crates" => "crates",
            "liter" or "liters" or "litre" or "litres" or "l" => "liters",
            _ => u
        };
    }

    private static bool IsMeals(string unit) => string.Equals(unit, "meals", StringComparison.OrdinalIgnoreCase);
    private static bool IsKg(string unit) => string.Equals(unit, "kg", StringComparison.OrdinalIgnoreCase);

    public static string UnitHeading(string unit)
    {
        var u = NormalizeUnit(unit);
        if (string.IsNullOrEmpty(u)) return "Units";
        return char.ToUpperInvariant(u[0]) + u[1..];
    }

    public static string FormatUnit(string unit, decimal qty)
    {
        var u = NormalizeUnit(unit);
        var singular = qty == 1m;
        var label = u switch
        {
            "kg" => "kg",
            "g" => "g",
            "ml" => "ml",
            "meals" => singular ? "meal" : "meals",
            "pieces" => singular ? "piece" : "pieces",
            "boxes" => singular ? "box" : "boxes",
            "packs" => singular ? "pack" : "packs",
            "bottles" => singular ? "bottle" : "bottles",
            "loaves" => singular ? "loaf" : "loaves",
            "portions" => singular ? "portion" : "portions",
            "trays" => singular ? "tray" : "trays",
            "bags" => singular ? "bag" : "bags",
            "crates" => singular ? "crate" : "crates",
            "liters" => singular ? "liter" : "liters",
            _ => u
        };
        return $"{Qty(qty)} {label}";
    }

    public string SparkHtml(
        IReadOnlyList<double?> values,
        IReadOnlyList<string> labels,
        Func<double?, string> valueFormatter,
        string emptyTip = "no data")
    {
        if (values.Count < 2) return "";

        var valid = values.Where(v => v.HasValue).Select(v => v!.Value).ToList();
        double max = valid.Count > 0 ? valid.Max() : 0;
        double min = valid.Count > 0 ? Math.Min(0, valid.Min()) : 0;
        double span = max - min;

        var coords = new List<string>(values.Count);
        var dots = new StringBuilder();

        for (var i = 0; i < values.Count; i++)
        {
            var xPct = i * 100.0 / (values.Count - 1);
            var hasVal = values[i].HasValue;
            var val = values[i] ?? 0;
            double y = !hasVal ? 27.0 : (span <= 0 ? 27.0 : 27.0 - (val - min) / span * 22.0);
            coords.Add($"{xPct.ToString("0.##", Inv)},{y.ToString("0.##", Inv)}");

            var yPct = y / 32.0 * 100.0;
            var tip = hasVal
                ? $"{labels[i]}: {valueFormatter(values[i])}"
                : $"{labels[i]}: {emptyTip}";
            var enc = WebUtility.HtmlEncode(tip);
            var cls = !hasVal ? "rp-spark-pt is-nodata" : (val > 0 ? "rp-spark-pt is-nonzero" : "rp-spark-pt");
            dots.Append(
                $"<button type=\"button\" class=\"{cls}\" style=\"left:{xPct.ToString("0.##", Inv)}%;top:{yPct.ToString("0.##", Inv)}%\" data-tip=\"{enc}\" aria-label=\"{enc}\"></button>");
        }

        var line = string.Join(" ", coords);
        return $"<div class=\"rp-spark-area\"><svg class=\"rp-spark\" viewBox=\"0 0 100 32\" preserveAspectRatio=\"none\" aria-hidden=\"true\"><polygon points=\"0,27 {line} 100,27\"/><polyline points=\"{line}\"/></svg>{dots}</div>";
    }

    public record PeriodTotals(
        int Pending,
        int Accepted,
        int Rejected,
        int Cancelled,
        int Completed,
        int ProvidersRequested,
        int ProvidersCompleted,
        decimal Meals,
        decimal Kg,
        decimal OtherTotal,
        double? AvgRating,
        int RatingCount)
    {
        public int Sent => Pending + Accepted + Rejected + Cancelled;
    }

    public record OtherUnitSummary(string Unit, decimal Quantity, decimal PrevQuantity);

    public record MonthRow(
        DateTime Month,
        int Requests,
        int Accepted,
        int Collected,
        int ProvidersCompleted,
        decimal Meals,
        decimal Kg,
        Dictionary<string, decimal> OtherUnits,
        double? Rating)
    {
        public decimal OtherTotal => OtherUnits.Values.Sum();
    }

    public record ProviderRow(string Name, int Sent, int Accepted, int Completed, decimal Kg);
    public record FeedbackRow(int Rating, string Comment, string Provider);
    public record CategoryRow(string Category, List<(string Unit, decimal Total)> Totals, string Summary, decimal Weight);
}
