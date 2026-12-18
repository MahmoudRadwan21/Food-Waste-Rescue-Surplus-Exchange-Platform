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
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly Database _db;

    public ReportsModel(Database db) => _db = db;

    [BindProperty(SupportsGet = true, Name = "months")]
    public int? MonthsParam { get; set; }

    public int Span => (MonthsParam is int v && Spans.Contains(v)) ? v : 6;

    public PeriodTotals Period { get; private set; } = new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
    public List<string> ExtraListingParts { get; private set; } = new();
    public ImpactTotals Rescued { get; private set; } = new(0, 0, 0, 0, null, null, null, null, 0, 0);
    public List<UnitRow> OtherUnits { get; private set; } = new();
    public List<MonthRow> Months { get; private set; } = new();
    public List<OrganizationRow> Organizations { get; private set; } = new();
    public List<CategoryLine> Categories { get; private set; } = new();
    public FunnelTotals Funnel { get; private set; } = new(0, 0, 0, 0, 0, 0);
    public int[] Stars { get; private set; } = new int[6];
    public List<CommentRow> Comments { get; private set; } = new();

    private int ProviderId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public int StarTotal => Stars.Sum();
    public bool HasActivity => Months.Any(m => m.Listings > 0 || m.Requests > 0 || m.Completed > 0);
    public bool HasImpact => Months.Any(m => m.Meals > 0 || m.Kg > 0 || m.OtherUnits.Count > 0);

    public int ChartTop
    {
        get
        {
            var peak = Months.Count == 0
                ? 0
                : Months.Max(m => Math.Max(m.Listings, Math.Max(m.Requests, m.Completed)));
            return Math.Max(2, peak + peak % 2);
        }
    }

    public int[] ChartTicks => new[] { ChartTop, ChartTop / 2, 0 };

    public decimal ImpactChartTop
    {
        get
        {
            var peak = Months.Count == 0 ? 0m : Months.Max(m => Math.Max(m.Meals, m.Kg));
            if (peak <= 0m) return 2m;
            var rounded = Math.Ceiling(peak);
            var even = (int)rounded + ((int)rounded % 2);
            return Math.Max(2, even);
        }
    }

    public int[] ImpactChartTicks
    {
        get
        {
            var top = (int)ImpactChartTop;
            return new[] { top, top / 2, 0 };
        }
    }

    public string? AcceptedShare => Period.Requests <= 0 ? null : Percent(Period.AcceptedRequests, Period.Requests);
    public string? CompletionShare => Period.ScheduledCollections <= 0 ? null : Percent(Period.CompletedCollections, Period.ScheduledCollections);
    public string? RatedShare => Period.CompletedCollections <= 0 ? null : Percent(Rescued.RatingCount, Period.CompletedCollections);
    public string? RescueRate => Funnel.Listed == 0 ? null : Percent(Funnel.Collected, Funnel.Listed);

    public string MealsText => Compact(Rescued.Meals);
    public string? MealsTitle => MealsText == Full(Rescued.Meals) ? null : Full(Rescued.Meals) + " meals";

    public string KgText => Compact(Rescued.Kg);
    public string? KgTitle => KgText == Full(Rescued.Kg) ? null : Full(Rescued.Kg) + " kg";

    public string ResponseText => Duration(Rescued.MedianResponseSeconds);
    public string RatingText => Rescued.AvgRating is null ? "No ratings yet" : Rescued.AvgRating.Value.ToString("0.0", Inv);
    public string RatingFillPct => Rescued.AvgRating is null ? "0%" : Math.Clamp(Rescued.AvgRating.Value / 5.0 * 100.0, 0, 100).ToString("0.#", Inv) + "%";

    public Trend? ListingsDelta => Delta(Period.Listings, Period.PrevListings, lowerIsBetter: false);
    public Trend? ReceivedDelta => Delta(Period.Requests, Period.PrevRequests, lowerIsBetter: false);
    public Trend? AcceptedDelta => Delta(Period.AcceptedRequests, Period.PrevAcceptedRequests, lowerIsBetter: false);
    public Trend? CompletedDelta => Delta(Period.CompletedCollections, Period.PrevCompletedCollections, lowerIsBetter: false);
    public Trend? MealsDelta => Delta(Rescued.Meals, Rescued.PrevMeals, lowerIsBetter: false);
    public Trend? KgDelta => Delta(Rescued.Kg, Rescued.PrevKg, lowerIsBetter: false);
    public Trend? ResponseDelta => DeltaDuration(Rescued.MedianResponseSeconds, Rescued.PrevMedianResponseSeconds);
    public Trend? RatingDelta => DeltaRating(Rescued.AvgRating, Rescued.PrevAvgRating);

    public void OnGet() => Load(Span);

    public IActionResult OnGetExport()
    {
        var s = Span;
        Load(s);

        var sb = new StringBuilder();
        sb.AppendLine($"Impact report (last {s} months)");
        sb.AppendLine($"Listings posted,{Period.Listings}");
        sb.AppendLine($"Requests received,{Period.Requests}");
        sb.AppendLine($"Requests accepted,{Period.AcceptedRequests}");
        sb.AppendLine($"Completed pickups,{Period.CompletedCollections}");
        sb.AppendLine($"Meals rescued,{Rescued.Meals.ToString("0.##", Inv)}");
        sb.AppendLine($"Food rescued (kg),{Rescued.Kg.ToString("0.##", Inv)}");
        foreach (var u in OtherUnits)
            sb.AppendLine($"Other rescued ({u.Unit}),{u.Quantity.ToString("0.##", Inv)}");
        sb.AppendLine($"Median time to accept,{CsvCell(ResponseText)}");
        sb.AppendLine($"Average rating,{(Rescued.AvgRating is double a ? a.ToString("0.0", Inv) : "")}");
        sb.AppendLine($"Rating count,{Rescued.RatingCount}");
        sb.AppendLine();
        sb.AppendLine("Month,Listings posted,Requests received,Requests accepted,Collections completed,Meals rescued,Food rescued (kg),Other rescued,Median accept (min),Average rating");
        foreach (var m in Months)
        {
            var otherTxt = m.OtherUnits.Count == 0 ? "" : string.Join("; ", m.OtherUnits.Select(u => FormatUnit(u.Unit, u.Quantity)));
            var medMin = m.MedianResponseSeconds is double sec ? Math.Round(sec / 60.0, 1).ToString("0.#", Inv) : "";
            var avgR = m.AvgRating is double ar ? ar.ToString("0.0", Inv) : "";
            sb.AppendLine($"{m.Month.ToString("yyyy-MM", Inv)},{m.Listings},{m.Requests},{m.Accepted},{m.Completed},{m.Meals.ToString("0.##", Inv)},{m.Kg.ToString("0.##", Inv)},{CsvCell(otherTxt)},{medMin},{avgR}");
        }

        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return File(bytes, "text/csv; charset=utf-8", $"impact-report-last-{s}-months.csv");
    }

    private static string CsvCell(string val) =>
        val.Contains(',') || val.Contains('"') || val.Contains('\n') ? "\"" + val.Replace("\"", "\"\"") + "\"" : val;

    public Trend? Delta(decimal now, decimal before, bool lowerIsBetter = false)
    {
        if (now == 0 && before == 0) return null;
        var diff = now - before;
        var basis = before == 0
            ? "None in the previous " + Span + " months"
            : "vs " + Compact(before) + " in the previous " + Span + " months";
        if (diff == 0) return new Trend("same", "same", "No change", basis);

        var isUp = diff > 0;
        var dir = isUp ? "up" : "down";
        var tone = lowerIsBetter ? (isUp ? "bad" : "good") : (isUp ? "good" : "bad");
        var sign = isUp ? "+" : "\u2212";
        var amount = sign + Compact(Math.Abs(diff));

        if (before == 0) return new Trend(dir, tone, amount + " new", basis);
        if (before < 10) return new Trend(dir, tone, amount, basis);

        var pctVal = Math.Round(100.0 * (double)(Math.Abs(diff) / before), MidpointRounding.AwayFromZero);
        if (pctVal >= 300 && isUp)
        {
            var mult = ((double)(now / before)).ToString("0.#", Inv);
            return new Trend(dir, tone, $"{amount} ({mult}\u00D7)", basis);
        }

        return new Trend(dir, tone, $"{amount} ({sign}{pctVal.ToString("0", Inv)}%)", basis);
    }

    public Trend? DeltaDuration(double? nowSeconds, double? prevSeconds)
    {
        if (nowSeconds is null) return null;
        if (prevSeconds is null)
            return new Trend("same", "same", "Baseline", "None in the previous " + Span + " months");

        var nowS = Math.Max(0, (long)Math.Round(nowSeconds.Value));
        var prevS = Math.Max(0, (long)Math.Round(prevSeconds.Value));
        var basis = "vs " + Duration(prevS) + " in the previous " + Span + " months";

        var diff = nowS - prevS;
        if (Math.Abs(diff) < 60 && (nowS >= 60 || prevS >= 60 || diff == 0))
            return new Trend("same", "same", "No change", basis);

        var isUp = diff > 0;
        var sign = isUp ? "+" : "\u2212";
        var deltaText = Math.Abs(diff) < 60 ? (Math.Abs(diff) + " s") : Duration(Math.Abs(diff));
        return new Trend(isUp ? "up" : "down", isUp ? "bad" : "good", sign + deltaText, basis);
    }

    public Trend? DeltaRating(double? now, double? prev)
    {
        if (now is null) return null;
        if (prev is null)
            return new Trend("same", "same", "Baseline", "None in the previous " + Span + " months");

        var basis = "vs " + prev.Value.ToString("0.0", Inv) + " in the previous " + Span + " months";
        var diff = Math.Round(now.Value - prev.Value, 1, MidpointRounding.AwayFromZero);
        if (Math.Abs(diff) < 0.05) return new Trend("same", "same", "No change", basis);

        var isUp = diff > 0;
        var sign = isUp ? "+" : "\u2212";
        return new Trend(isUp ? "up" : "down", isUp ? "good" : "bad", $"{sign}{Math.Abs(diff).ToString("0.0", Inv)}", basis);
    }

    public static string Height(decimal value, decimal top) =>
        value <= 0 || top <= 0 ? "0" : Math.Max(2.0, (double)(100m * value / top)).ToString("0.##", Inv);

    public static string Qty(decimal value) => value.ToString("0.##", Inv);
    public static string Full(decimal value) => value.ToString("#,##0.##", Inv);

    public static string Compact(decimal value)
    {
        var abs = Math.Abs(value);
        if (abs >= 999950m) return (value / 1000000m).ToString("0.##", Inv) + "M";
        if (abs >= 10000m) return (value / 1000m).ToString("0.#", Inv) + "K";
        return Full(value);
    }

    public static string Percent(int part, int whole)
    {
        if (whole <= 0) return "0%";
        return Math.Clamp(Math.Round(100.0 * part / whole, MidpointRounding.AwayFromZero), 0, 100).ToString("0", Inv) + "%";
    }

    public static string Share(int part, int whole) =>
        part <= 0 || whole <= 0 ? "0" : Math.Max(2.0, Math.Min(100.0, 100.0 * part / whole)).ToString("0.##", Inv);

    public static string UnitHeading(string unit) => unit.Trim().ToLowerInvariant() switch
    {
        "box" => "Boxes",
        "tray" => "Trays",
        "pack" => "Packs",
        "bag" => "Bags",
        "liter" or "litre" => "Liters",
        "piece" => "Pieces",
        "bottle" => "Bottles",
        "item" => "Items",
        var u when u.EndsWith("s") => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(u),
        var u => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(u) + "s"
    };

    public static string FormatUnit(string unit, decimal qty)
    {
        var amount = Compact(qty);
        var u = unit.Trim().ToLowerInvariant();
        if (qty == 1m) return $"{amount} {u}";
        return u switch
        {
            "box" => $"{amount} boxes",
            "tray" => $"{amount} trays",
            "pack" => $"{amount} packs",
            "bag" => $"{amount} bags",
            "liter" or "litre" => $"{amount} {u}s",
            "piece" => $"{amount} pieces",
            "bottle" => $"{amount} bottles",
            "item" => $"{amount} items",
            _ => u.EndsWith("s") ? $"{amount} {u}" : $"{amount} {u}s"
        };
    }

    public static string Duration(double? seconds)
    {
        if (seconds is null) return "No data yet";
        var s = Math.Max(0, (long)Math.Round(seconds.Value));
        if (s < 60) return "Under a minute";
        var m = s / 60;
        if (m < 60) return m + " min";
        var h = m / 60;
        if (h < 24) return m % 60 == 0 ? h + " h" : h + " h " + (m % 60) + " min";
        var d = h / 24;
        return h % 24 == 0 ? d + " d" : d + " d " + (h % 24) + " h";
    }

    public string Spark(Func<MonthRow, decimal?> pick, Func<MonthRow, decimal?, string> labelFmt, double? fixedMax = null)
    {
        var ordered = Months.OrderBy(m => m.Month).ToList();
        var values = ordered.Select(pick).ToList();
        if (values.Count < 2 || values.All(v => v is null || v <= 0)) return string.Empty;

        var top = fixedMax is > 0 ? (decimal)fixedMax.Value : values.Where(v => v.HasValue).Max()!.Value;
        if (top <= 0) return string.Empty;

        var hasNulls = values.Any(v => !v.HasValue);
        var polyPts = new List<string>(values.Count);
        var dots = new StringBuilder();

        for (var i = 0; i < ordered.Count; i++)
        {
            var raw = values[i];
            var xPct = 100.0 * i / (ordered.Count - 1);
            var tip = System.Net.WebUtility.HtmlEncode(labelFmt(ordered[i], raw));

            if (!raw.HasValue)
            {
                dots.Append($"<button type=\"button\" class=\"rp-spark-pt is-nodata\" style=\"left:{xPct.ToString("0.##", Inv)}%;top:84.38%\" data-tip=\"{tip}\" aria-label=\"{tip}\"></button>");
                continue;
            }

            var v = Math.Max(0m, raw.Value);
            var ySvg = 27.0 - 22.0 * Math.Min(1.0, (double)(v / top));
            var yPct = ySvg / 32.0 * 100.0;
            polyPts.Add(xPct.ToString("0.##", Inv) + "," + ySvg.ToString("0.##", Inv));

            var nz = v > 0 ? " is-nonzero" : "";
            dots.Append($"<button type=\"button\" class=\"rp-spark-pt{nz}\" style=\"left:{xPct.ToString("0.##", Inv)}%;top:{yPct.ToString("0.##", Inv)}%\" data-tip=\"{tip}\" aria-label=\"{tip}\"></button>");
        }

        var line = string.Join(" ", polyPts);
        var area = !hasNulls && fixedMax is null && polyPts.Count >= 2 ? $"<polygon points=\"0,27 {line} 100,27\"/>" : "";
        var poly = polyPts.Count >= 2 ? $"<polyline points=\"{line}\"/>" : "";
        return $"<div class=\"rp-spark-wrap\"><div class=\"rp-spark-area\"><svg class=\"rp-spark\" viewBox=\"0 0 100 32\" preserveAspectRatio=\"none\" aria-hidden=\"true\" focusable=\"false\">{area}{poly}</svg>{dots}</div></div>";
    }

    private static double? Median(List<double> values)
    {
        if (values.Count == 0) return null;
        values.Sort();
        var n = values.Count;
        if (n % 2 == 1) return values[n / 2];
        return (values[n / 2 - 1] + values[n / 2]) / 2.0;
    }

    private void Load(int span)
    {
        SqlParameter[] Args() => new[]
        {
            new SqlParameter("@p", ProviderId),
            new SqlParameter("@months", span)
        };

        var today = DateTime.Today;
        var thisMonth = new DateTime(today.Year, today.Month, 1);
        var fromDate = thisMonth.AddMonths(1 - span);
        var prevDate = fromDate.AddMonths(-span);

        const string Range = @"
DECLARE @from DATETIME2 = DATEADD(MONTH, 1 - @months, DATEFROMPARTS(YEAR(SYSDATETIME()), MONTH(SYSDATETIME()), 1));
DECLARE @prev DATETIME2 = DATEADD(MONTH, -@months, @from);
";

        var baseCounts = _db.Query(Range + @"
SELECT
 (SELECT COUNT(*) FROM Food_Listing WHERE provider_id = @p AND created_at >= @from),
 (SELECT COUNT(*) FROM Food_Listing WHERE provider_id = @p AND created_at >= @prev AND created_at < @from),
 (SELECT COUNT(*) FROM Collection_Request r JOIN Food_Listing l ON l.listing_id = r.listing_id WHERE l.provider_id = @p AND r.request_date >= @from),
 (SELECT COUNT(*) FROM Collection_Request r JOIN Food_Listing l ON l.listing_id = r.listing_id WHERE l.provider_id = @p AND r.request_date >= @prev AND r.request_date < @from),
 (SELECT COUNT(*) FROM Collection_Request r JOIN Food_Listing l ON l.listing_id = r.listing_id WHERE l.provider_id = @p AND r.request_date >= @from AND r.request_status = 'Accepted'),
 (SELECT COUNT(*) FROM Collection_Request r JOIN Food_Listing l ON l.listing_id = r.listing_id WHERE l.provider_id = @p AND r.request_date >= @prev AND r.request_date < @from AND r.request_status = 'Accepted'),
 (SELECT COUNT(*) FROM Scheduled_Collection sc JOIN Collection_Request r ON r.request_id = sc.request_id JOIN Food_Listing l ON l.listing_id = r.listing_id WHERE l.provider_id = @p AND sc.scheduled_time >= @from),
 (SELECT COUNT(*) FROM Scheduled_Collection sc JOIN Collection_Request r ON r.request_id = sc.request_id JOIN Food_Listing l ON l.listing_id = r.listing_id WHERE l.provider_id = @p AND sc.scheduled_time >= @from AND sc.collection_status = 'Completed'),
 (SELECT COUNT(*) FROM Scheduled_Collection sc JOIN Collection_Request r ON r.request_id = sc.request_id JOIN Food_Listing l ON l.listing_id = r.listing_id WHERE l.provider_id = @p AND sc.scheduled_time >= @prev AND sc.scheduled_time < @from AND sc.collection_status = 'Completed')",
            r => Enumerable.Range(0, 9).Select(r.GetInt32).ToArray(),
            Args()).First();

        var listingStatuses = _db.Query(Range + @"
SELECT listing_status,
       CASE WHEN listing_status = 'Available' AND expiry_date < SYSDATETIME() THEN 1 ELSE 0 END,
       COUNT(*)
FROM Food_Listing
WHERE provider_id = @p AND created_at >= @from
GROUP BY listing_status, CASE WHEN listing_status = 'Available' AND expiry_date < SYSDATETIME() THEN 1 ELSE 0 END",
            r => (Status: r.GetString(0), Overdue: r.GetInt32(1) == 1, Count: r.GetInt32(2)),
            Args());

        var activeL = listingStatuses.Where(x => x.Status == "Available" && !x.Overdue).Sum(x => x.Count);
        var expiredL = listingStatuses.Where(x => x.Status == "Expired" || (x.Status == "Available" && x.Overdue)).Sum(x => x.Count);
        var removedL = listingStatuses.Where(x => x.Status == "Removed").Sum(x => x.Count);

        ExtraListingParts = listingStatuses
            .Where(x => x.Status != "Available" && x.Status != "Expired" && x.Status != "Removed" && x.Count > 0)
            .GroupBy(x => x.Status)
            .Select(g => (Status: g.Key.ToLowerInvariant(), Count: g.Sum(x => x.Count)))
            .OrderByDescending(x => x.Count)
            .Select(x => $"{x.Count} {x.Status}")
            .ToList();

        var reqStatuses = _db.Query(Range + @"
SELECT r.request_status, COUNT(*)
FROM Collection_Request r
JOIN Food_Listing l ON l.listing_id = r.listing_id
WHERE l.provider_id = @p AND r.request_date >= @from
GROUP BY r.request_status",
            r => (Status: r.GetString(0), Count: r.GetInt32(1)),
            Args());
        int ReqCount(string s) => reqStatuses.Where(x => x.Status == s).Sum(x => x.Count);

        var schedStatuses = _db.Query(Range + @"
SELECT sc.collection_status, COUNT(*)
FROM Scheduled_Collection sc
JOIN Collection_Request r ON r.request_id = sc.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
WHERE l.provider_id = @p AND sc.scheduled_time >= @from
GROUP BY sc.collection_status",
            r => (Status: r.GetString(0), Count: r.GetInt32(1)),
            Args());
        int SchedCount(string s) => schedStatuses.Where(x => x.Status == s).Sum(x => x.Count);

        Period = new PeriodTotals(
            baseCounts[0], baseCounts[1], activeL, expiredL, removedL,
            baseCounts[2], baseCounts[3], baseCounts[4], baseCounts[5], ReqCount("Pending"), ReqCount("Rejected"), ReqCount("Cancelled"),
            baseCounts[6], baseCounts[7], baseCounts[8], SchedCount("Scheduled"), SchedCount("Missed"));

        var weightSums = _db.Query(Range + @"
SELECT
 (SELECT ISNULL(SUM(CASE WHEN sc.scheduled_time >= @from THEN i.quantity ELSE 0 END), 0)
    FROM Scheduled_Collection sc
    JOIN Collection_Request r ON r.request_id = sc.request_id
    JOIN Food_Listing l ON l.listing_id = r.listing_id
    JOIN Listing_Food_Item i ON i.listing_id = l.listing_id
   WHERE l.provider_id = @p AND sc.collection_status = 'Completed' AND LOWER(LTRIM(RTRIM(i.unit))) = 'meal' AND sc.scheduled_time >= @prev),
 (SELECT ISNULL(SUM(CASE WHEN sc.scheduled_time < @from THEN i.quantity ELSE 0 END), 0)
    FROM Scheduled_Collection sc
    JOIN Collection_Request r ON r.request_id = sc.request_id
    JOIN Food_Listing l ON l.listing_id = r.listing_id
    JOIN Listing_Food_Item i ON i.listing_id = l.listing_id
   WHERE l.provider_id = @p AND sc.collection_status = 'Completed' AND LOWER(LTRIM(RTRIM(i.unit))) = 'meal' AND sc.scheduled_time >= @prev),
 (SELECT ISNULL(SUM(CASE WHEN sc.scheduled_time >= @from THEN i.quantity ELSE 0 END), 0)
    FROM Scheduled_Collection sc
    JOIN Collection_Request r ON r.request_id = sc.request_id
    JOIN Food_Listing l ON l.listing_id = r.listing_id
    JOIN Listing_Food_Item i ON i.listing_id = l.listing_id
   WHERE l.provider_id = @p AND sc.collection_status = 'Completed' AND LOWER(LTRIM(RTRIM(i.unit))) = 'kg' AND sc.scheduled_time >= @prev),
 (SELECT ISNULL(SUM(CASE WHEN sc.scheduled_time < @from THEN i.quantity ELSE 0 END), 0)
    FROM Scheduled_Collection sc
    JOIN Collection_Request r ON r.request_id = sc.request_id
    JOIN Food_Listing l ON l.listing_id = r.listing_id
    JOIN Listing_Food_Item i ON i.listing_id = l.listing_id
   WHERE l.provider_id = @p AND sc.collection_status = 'Completed' AND LOWER(LTRIM(RTRIM(i.unit))) = 'kg' AND sc.scheduled_time >= @prev)",
            r => (r.GetDecimal(0), r.GetDecimal(1), r.GetDecimal(2), r.GetDecimal(3)),
            Args()).First();

        var responseRows = _db.Query(Range + @"
SELECT r.request_date, DATEDIFF(SECOND, r.request_date, d.decided_at)
FROM Collection_Request r
JOIN Food_Listing l ON l.listing_id = r.listing_id
CROSS APPLY (SELECT MIN(g.changed_at) AS decided_at
               FROM Request_Status_Log g
              WHERE g.request_id = r.request_id AND g.new_status = 'Accepted') d
WHERE l.provider_id = @p AND r.request_status = 'Accepted'
  AND r.request_date >= @prev AND d.decided_at IS NOT NULL AND d.decided_at >= r.request_date",
            r => (Date: r.GetDateTime(0), Secs: Convert.ToDouble(r.GetValue(1), Inv)),
            Args());

        var ratingRows = _db.Query(Range + @"
SELECT sc.scheduled_time, f.rating
FROM Collection_Feedback f
JOIN Scheduled_Collection sc ON sc.collection_id = f.collection_id
JOIN Collection_Request r ON r.request_id = sc.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
WHERE l.provider_id = @p AND sc.collection_status = 'Completed' AND sc.scheduled_time >= @prev",
            r => (Date: r.GetDateTime(0), Rating: Convert.ToDouble(r.GetValue(1), Inv)),
            Args());

        var currResp = responseRows.Where(x => x.Date >= fromDate).Select(x => x.Secs).ToList();
        var prevResp = responseRows.Where(x => x.Date >= prevDate && x.Date < fromDate).Select(x => x.Secs).ToList();

        var currRatings = ratingRows.Where(x => x.Date >= fromDate).Select(x => x.Rating).ToList();
        var prevRatings = ratingRows.Where(x => x.Date >= prevDate && x.Date < fromDate).Select(x => x.Rating).ToList();

        Rescued = new ImpactTotals(
            weightSums.Item1, weightSums.Item2,
            weightSums.Item3, weightSums.Item4,
            Median(currResp), Median(prevResp),
            currRatings.Count == 0 ? null : currRatings.Average(),
            prevRatings.Count == 0 ? null : prevRatings.Average(),
            currRatings.Count, prevRatings.Count);

        var otherRows = _db.Query(Range + @"
SELECT DATEFROMPARTS(YEAR(sc.scheduled_time), MONTH(sc.scheduled_time), 1),
       LOWER(LTRIM(RTRIM(i.unit))),
       ISNULL(SUM(i.quantity), 0)
FROM Scheduled_Collection sc
JOIN Collection_Request r ON r.request_id = sc.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
JOIN Listing_Food_Item i ON i.listing_id = l.listing_id
WHERE l.provider_id = @p
  AND sc.collection_status = 'Completed'
  AND sc.scheduled_time >= @prev
  AND LOWER(LTRIM(RTRIM(i.unit))) NOT IN ('meal', 'kg')
GROUP BY DATEFROMPARTS(YEAR(sc.scheduled_time), MONTH(sc.scheduled_time), 1), LOWER(LTRIM(RTRIM(i.unit)))
HAVING ISNULL(SUM(i.quantity), 0) > 0",
            r => (Month: r.GetDateTime(0), Unit: r.GetString(1), Qty: Convert.ToDecimal(r.GetValue(2), Inv)),
            Args());

        OtherUnits = otherRows
            .Where(x => x.Month >= fromDate)
            .GroupBy(x => x.Unit)
            .Select(g => new UnitRow(
                g.Key,
                g.Sum(x => x.Qty),
                otherRows.Where(x => x.Unit == g.Key && x.Month >= prevDate && x.Month < fromDate).Sum(x => x.Qty)))
            .OrderByDescending(u => u.Quantity)
            .ThenBy(u => u.Unit)
            .ToList();

        var monthBases = _db.Query(@"
WITH m AS (
    SELECT DATEFROMPARTS(YEAR(SYSDATETIME()), MONTH(SYSDATETIME()), 1) AS month_start, 1 AS n
    UNION ALL
    SELECT DATEADD(MONTH, -1, month_start), n + 1 FROM m WHERE n < @months
)
SELECT m.month_start,
       (SELECT COUNT(*)
          FROM Food_Listing l
         WHERE l.provider_id = @p
           AND l.created_at >= m.month_start
           AND l.created_at < DATEADD(MONTH, 1, m.month_start)),
       (SELECT COUNT(*)
          FROM Collection_Request r
          JOIN Food_Listing l ON l.listing_id = r.listing_id
         WHERE l.provider_id = @p
           AND r.request_date >= m.month_start
           AND r.request_date < DATEADD(MONTH, 1, m.month_start)),
       (SELECT COUNT(*)
          FROM Collection_Request r
          JOIN Food_Listing l ON l.listing_id = r.listing_id
         WHERE l.provider_id = @p AND r.request_status = 'Accepted'
           AND r.request_date >= m.month_start
           AND r.request_date < DATEADD(MONTH, 1, m.month_start)),
       (SELECT COUNT(*)
          FROM Scheduled_Collection sc
          JOIN Collection_Request r ON r.request_id = sc.request_id
          JOIN Food_Listing l ON l.listing_id = r.listing_id
         WHERE l.provider_id = @p AND sc.collection_status = 'Completed'
           AND sc.scheduled_time >= m.month_start
           AND sc.scheduled_time < DATEADD(MONTH, 1, m.month_start)),
       (SELECT ISNULL(SUM(i.quantity), 0)
          FROM Scheduled_Collection sc
          JOIN Collection_Request r ON r.request_id = sc.request_id
          JOIN Food_Listing l ON l.listing_id = r.listing_id
          JOIN Listing_Food_Item i ON i.listing_id = l.listing_id
         WHERE l.provider_id = @p AND sc.collection_status = 'Completed' AND LOWER(LTRIM(RTRIM(i.unit))) = 'meal'
           AND sc.scheduled_time >= m.month_start
           AND sc.scheduled_time < DATEADD(MONTH, 1, m.month_start)),
       (SELECT ISNULL(SUM(i.quantity), 0)
          FROM Scheduled_Collection sc
          JOIN Collection_Request r ON r.request_id = sc.request_id
          JOIN Food_Listing l ON l.listing_id = r.listing_id
          JOIN Listing_Food_Item i ON i.listing_id = l.listing_id
         WHERE l.provider_id = @p AND sc.collection_status = 'Completed' AND LOWER(LTRIM(RTRIM(i.unit))) = 'kg'
           AND sc.scheduled_time >= m.month_start
           AND sc.scheduled_time < DATEADD(MONTH, 1, m.month_start))
FROM m
ORDER BY m.month_start ASC",
            r => (
                Month: r.GetDateTime(0),
                Listings: r.GetInt32(1),
                Requests: r.GetInt32(2),
                Accepted: r.GetInt32(3),
                Completed: r.GetInt32(4),
                Meals: r.GetDecimal(5),
                Kg: r.GetDecimal(6)),
            Args());

        Months = monthBases.Select(mb =>
        {
            var nextM = mb.Month.AddMonths(1);
            var mResp = responseRows.Where(x => x.Date >= mb.Month && x.Date < nextM).Select(x => x.Secs).ToList();
            var mRate = ratingRows.Where(x => x.Date >= mb.Month && x.Date < nextM).Select(x => x.Rating).ToList();
            var mOther = otherRows
                .Where(x => x.Month == mb.Month)
                .OrderByDescending(x => x.Qty)
                .Select(x => new UnitRow(x.Unit, x.Qty, 0))
                .ToList();

            return new MonthRow(
                mb.Month, mb.Listings, mb.Requests, mb.Accepted, mb.Completed,
                mb.Meals, mb.Kg, mOther,
                Median(mResp),
                mRate.Count == 0 ? null : mRate.Average(),
                mRate.Count);
        }).ToList();

        Funnel = _db.Query(Range + @"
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
      WHERE l.provider_id = @p AND l.created_at >= @from AND l.listing_status <> 'Removed') x",
            r => new FunnelTotals(r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3), r.GetInt32(4), r.GetInt32(5)),
            Args()).First();

        Stars = new int[6];
        foreach (var row in _db.Query(Range + @"
SELECT CAST(f.rating AS INT), COUNT(*)
FROM Collection_Feedback f
JOIN Scheduled_Collection c ON c.collection_id = f.collection_id
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
WHERE l.provider_id = @p AND c.collection_status = 'Completed' AND c.scheduled_time >= @from
GROUP BY CAST(f.rating AS INT)",
            r => new StarRow(r.GetInt32(0), r.GetInt32(1)),
            Args()))
        {
            if (row.Stars >= 1 && row.Stars <= 5) Stars[row.Stars] = row.Count;
        }

        Comments = _db.Query(Range + @"
SELECT TOP 3 o.organization_name, CAST(f.rating AS INT), f.comment
FROM Collection_Feedback f
JOIN Scheduled_Collection c ON c.collection_id = f.collection_id
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
JOIN Recipient_Organization o ON o.user_id = r.recipient_id
WHERE l.provider_id = @p AND c.collection_status = 'Completed' AND c.scheduled_time >= @from
  AND f.comment IS NOT NULL AND LEN(f.comment) > 0
ORDER BY f.feedback_date DESC, f.feedback_id DESC",
            r => new CommentRow(r.GetString(0), r.GetInt32(1), r.GetString(2).Trim()),
            Args());

        Organizations = _db.Query(Range + @"
SELECT TOP 5 o.organization_name, COUNT(*) AS completed
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
JOIN Recipient_Organization o ON o.user_id = r.recipient_id
WHERE l.provider_id = @p AND c.collection_status = 'Completed' AND c.scheduled_time >= @from
GROUP BY o.user_id, o.organization_name
ORDER BY completed DESC, o.organization_name",
            r => new OrganizationRow(r.GetString(0), r.GetInt32(1)),
            Args());

        var rows = _db.Query(Range + @"
SELECT ISNULL(cat.category_name, N'Uncategorised'), i.unit, SUM(i.quantity)
FROM Scheduled_Collection c
JOIN Collection_Request r ON r.request_id = c.request_id
JOIN Food_Listing l ON l.listing_id = r.listing_id
JOIN Listing_Food_Item i ON i.listing_id = l.listing_id
LEFT JOIN Food_Category cat ON cat.category_id = i.category_id
WHERE l.provider_id = @p AND c.collection_status = 'Completed' AND c.scheduled_time >= @from
GROUP BY ISNULL(cat.category_name, N'Uncategorised'), i.unit
ORDER BY 1, 2",
            r => new CategoryRow(r.GetString(0), r.GetString(1), r.GetDecimal(2)),
            Args());

        Categories = rows
            .GroupBy(x => x.Category)
            .Select(g => new CategoryLine(g.Key, string.Join(", ", g.Select(x => FormatUnit(x.Unit, x.Quantity)))))
            .ToList();
    }

    public record PeriodTotals(
        int Listings, int PrevListings, int ActiveListings, int ExpiredListings, int RemovedListings,
        int Requests, int PrevRequests, int AcceptedRequests, int PrevAcceptedRequests, int PendingRequests, int RejectedRequests, int CancelledRequests,
        int ScheduledCollections, int CompletedCollections, int PrevCompletedCollections, int UpcomingCollections, int MissedCollections);

    public record ImpactTotals(
        decimal Meals, decimal PrevMeals,
        decimal Kg, decimal PrevKg,
        double? MedianResponseSeconds, double? PrevMedianResponseSeconds,
        double? AvgRating, double? PrevAvgRating,
        int RatingCount, int PrevRatingCount);

    public record UnitRow(string Unit, decimal Quantity, decimal PrevQuantity);

    public record MonthRow(
        DateTime Month, int Listings, int Requests, int Accepted, int Completed,
        decimal Meals, decimal Kg, List<UnitRow> OtherUnits,
        double? MedianResponseSeconds, double? AvgRating, int RatingCount)
    {
        public string Label => Month.ToString("MMMM yyyy", Inv);
        public string ShortLabel => Month.ToString("MMM", Inv);
        public bool IsCurrent => Month.Year == DateTime.Now.Year && Month.Month == DateTime.Now.Month;
    }

    public record OrganizationRow(string Name, int Completed);
    public record CategoryRow(string Category, string Unit, decimal Quantity);
    public record CategoryLine(string Category, string Amounts);
    public record FunnelTotals(int Listed, int Requested, int Accepted, int Collected, int Expired, int Missed);
    public record StarRow(int Stars, int Count);
    public record CommentRow(string Organization, int Rating, string Text);
    public record Trend(string Direction, string Tone, string Text, string Basis);
}
