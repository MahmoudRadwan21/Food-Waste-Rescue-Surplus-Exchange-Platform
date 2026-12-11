using System.Security.Claims;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Provider;

public class DashboardModel : PageModel
{
    private readonly Database _db;

    public DashboardModel(Database db)
    {
        _db = db;
    }

    private int ProviderId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public DateTime Now { get; private set; }

    public int ActiveListings { get; private set; }

    public int CompletedThisMonth { get; private set; }

    public int PendingTotal { get; private set; }

    public int ExpiringTotal { get; private set; }

    public List<PendingView> Pending { get; private set; } = new();

    public List<ExpiringView> Expiring { get; private set; } = new();
    public List<ActivityView> Activity { get; private set; } = new();

    public string Summary
    {
        get
        {
            var parts = new List<string>();
            if (PendingTotal > 0)
            {
                parts.Add($"{PendingTotal} {(PendingTotal == 1 ? "request is" : "requests are")} waiting");
            }
            if (ExpiringTotal > 0)
            {
                parts.Add($"{ExpiringTotal} {(ExpiringTotal == 1 ? "listing expires" : "listings expire")} in the next 24 hours");
            }
            return parts.Count == 0
                ? "Nothing needs your attention right now."
                : string.Join(". ", parts) + ".";
        }
    }

    public void OnGet()
    {
        var numbers = _db.Query(
            @"SELECT
                  (SELECT COUNT(*) FROM Food_Listing
                   WHERE provider_id = @p AND listing_status = 'Available' AND expiry_date >= SYSDATETIME()),
                  (SELECT COUNT(*)
                   FROM Scheduled_Collection sc
                   JOIN Collection_Request r ON r.request_id = sc.request_id
                   JOIN Food_Listing f ON f.listing_id = r.listing_id
                   WHERE f.provider_id = @p
                     AND sc.collection_status = 'Completed'
                     AND sc.scheduled_time >= DATEFROMPARTS(YEAR(SYSDATETIME()), MONTH(SYSDATETIME()), 1)
                     AND sc.scheduled_time < DATEADD(MONTH, 1, DATEFROMPARTS(YEAR(SYSDATETIME()), MONTH(SYSDATETIME()), 1))),
                  SYSDATETIME()",
            r => (Active: r.GetInt32(0), Completed: r.GetInt32(1), Now: r.GetDateTime(2)),
            new SqlParameter("@p", ProviderId)).First();
        ActiveListings = numbers.Active;
        CompletedThisMonth = numbers.Completed;
        Now = numbers.Now;

        var pendingTotal = 0;
        Pending = _db.Query(
            @"SELECT TOP 6 f.listing_id, f.title, o.organization_name, r.request_date, r.message, COUNT(*) OVER ()
              FROM Collection_Request r
              JOIN Food_Listing f ON f.listing_id = r.listing_id
              JOIN Recipient_Organization o ON o.user_id = r.recipient_id
              WHERE f.provider_id = @p AND r.request_status = 'Pending'
              ORDER BY r.request_date, r.request_id",
            r =>
            {
                pendingTotal = r.GetInt32(5);
                return new PendingView(
                    r.GetInt32(0),
                    r.GetString(1),
                    r.GetString(2),
                    r.GetDateTime(3),
                    r.IsDBNull(4) ? null : r.GetString(4));
            },
            new SqlParameter("@p", ProviderId));
        PendingTotal = pendingTotal;

        var expiringTotal = 0;
        Expiring = _db.Query(
            @"SELECT TOP 6 f.listing_id, f.title, f.expiry_date,
                     (SELECT COUNT(*) FROM Collection_Request r
                      WHERE r.listing_id = f.listing_id AND r.request_status = 'Pending'),
                     COUNT(*) OVER ()
              FROM Food_Listing f
              WHERE f.provider_id = @p
                AND f.listing_status = 'Available'
                AND f.expiry_date >= SYSDATETIME()
                AND f.expiry_date < DATEADD(HOUR, 24, SYSDATETIME())
              ORDER BY f.expiry_date, f.listing_id",
            r =>
            {
                expiringTotal = r.GetInt32(4);
                return new ExpiringView(r.GetInt32(0), r.GetString(1), r.GetDateTime(2), r.GetInt32(3));
            },
            new SqlParameter("@p", ProviderId));
        ExpiringTotal = expiringTotal;
        Activity = _db.Query(
            @"SELECT TOP 5 f.listing_id, f.title, o.organization_name, l.new_status, l.changed_at
              FROM Request_Status_Log l
              JOIN Collection_Request r ON r.request_id = l.request_id
              JOIN Food_Listing f ON f.listing_id = r.listing_id
              JOIN Recipient_Organization o ON o.user_id = r.recipient_id
              WHERE f.provider_id = @p
              ORDER BY l.changed_at DESC, l.log_no DESC, l.request_id DESC",
            r => new ActivityView(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetDateTime(4)),
            new SqlParameter("@p", ProviderId));
    }

    public record PendingView(int ListingId, string Title, string Recipient, DateTime Requested, string? Message);

    public record ExpiringView(int ListingId, string Title, DateTime Expiry, int Pending);
    public record ActivityView(int ListingId, string Title, string Recipient, string Status, DateTime At);
    public static string Verb(string status) => status switch
    {
        "Pending" => "requested",
        "Accepted" => "request accepted for",
        "Rejected" => "request rejected for",
        "Cancelled" => "cancelled their request for",
        _ => status
    };
}