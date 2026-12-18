using System.Globalization;

namespace FoodWasteRescue.Web.Pages.Admin;

public static class AdminUi
{
    public static string Tone(string status) => status switch
    {
        "Available" or "Active" or "Accepted" or "Resolved" or "Completed" => "ok",
        "Pending" or "Open" or "Reserved" or "Scheduled" => "warn",
        "Under Review" => "review",
        "Removed" or "Rejected" or "Suspended" or "Missed" or "Expired" => "danger",
        _ => "done"
    };

    public static string Badge(string status) => "badge " + Tone(status);

    public static string Stamp(DateTime value) =>
        value.ToString(value.Year == DateTime.Now.Year ? "d MMM, HH:mm" : "d MMM yyyy, HH:mm", CultureInfo.InvariantCulture);

    public static string Day(DateTime value) =>
        value.ToString(value.Year == DateTime.Now.Year ? "d MMM" : "d MMM yyyy", CultureInfo.InvariantCulture);

    public static string Amount(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    public static string Duration(double? minutes)
    {
        if (minutes is null) return "No data yet";
        var total = (int)Math.Round(minutes.Value);
        if (total < 60) return total + " min";
        return total % 60 == 0 ? (total / 60) + " h" : (total / 60) + " h " + (total % 60) + " min";
    }

    public static string CleanQuery(string? q)
    {
        var s = q?.Trim();
        if (string.IsNullOrEmpty(s)) return string.Empty;
        return s.Length > 100 ? s[..100] : s;
    }

    public static string EscapeLike(string s) =>
        s.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_").Replace("[", "\\[");
}
