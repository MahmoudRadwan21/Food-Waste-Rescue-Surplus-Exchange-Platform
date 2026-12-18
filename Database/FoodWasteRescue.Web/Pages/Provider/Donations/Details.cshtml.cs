using System.Globalization;
using System.Security.Claims;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Provider.Donations;

public class DetailsModel : PageModel
{
    private readonly Database _db;

    public DetailsModel(Database db)
    {
        _db = db;
    }

    private int ProviderId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [BindProperty(SupportsGet = true)]
    public int Id { get; set; }

    public ListingView Listing { get; private set; } = null!;

    public List<ItemView> Items { get; private set; } = new();

    public List<RequestView> Requests { get; private set; } = new();

    public bool CanEdit => Listing.Status == "Available";

    public bool CanDelete => Requests.Count == 0 && Listing.Status != "Removed";

    public int PendingCount => Requests.Count(r => r.Status == "Pending");

    public string? EditBlockedReason =>
        CanEdit ? null
        : Listing.Status == "Removed" ? "An admin removed this listing, so it cannot be edited."
        : $"Only Available listings can be edited. This one is {Listing.Status}.";

    public string? DeleteBlockedReason =>
        CanDelete ? null
        : Listing.Status == "Removed" ? "An admin removed this listing. It is kept for the record."
        : "A listing with requests cannot be deleted.";

    public IActionResult OnGet()
    {
        var header = _db.Query(
            @"SELECT f.title, f.description, f.listing_status, f.pickup_window_start, f.pickup_window_end,
                     f.expiry_date, f.storage_conditions, f.created_at,
                     l.location_name, l.street, l.area, l.city, l.access_notes,
                     f.removal_reason, f.removal_date, a.full_name, SYSDATETIME()
              FROM Food_Listing f
              JOIN Pickup_Location l ON l.location_id = f.location_id
              LEFT JOIN Administrator a ON a.user_id = f.removed_by
              WHERE f.listing_id = @id AND f.provider_id = @p",
            r => new ListingView(
                r.GetString(0),
                Opt(r, 1),
                r.GetString(2),
                r.GetDateTime(3),
                r.GetDateTime(4),
                r.GetDateTime(5),
                Opt(r, 6),
                r.GetDateTime(7),
                r.GetString(8),
                r.GetString(9),
                r.GetString(10),
                r.GetString(11),
                Opt(r, 12),
                Opt(r, 13),
                r.IsDBNull(14) ? (DateTime?)null : r.GetDateTime(14),
                Opt(r, 15),
                r.GetDateTime(16)),
            new SqlParameter("@id", Id),
            new SqlParameter("@p", ProviderId)).FirstOrDefault();

        if (header is null) return NotFound();
        Listing = header;

        Items = _db.Query(
            @"SELECT i.item_no, i.item_name, i.quantity, i.unit, c.category_name, i.allergen_notes
              FROM Listing_Food_Item i
              JOIN Food_Category c ON c.category_id = i.category_id
              WHERE i.listing_id = @id
              ORDER BY i.item_no",
            r => new ItemView(
                r.GetInt32(0),
                r.GetString(1),
                r.GetDecimal(2),
                r.GetString(3),
                r.GetString(4),
                Opt(r, 5)),
            new SqlParameter("@id", Id));

        Requests = _db.Query(
            @"SELECT r.request_id, o.organization_name, o.contact_person, r.request_status,
                     r.request_date, r.message, sc.scheduled_time, sc.collection_status
              FROM Collection_Request r
              JOIN Recipient_Organization o ON o.user_id = r.recipient_id
              LEFT JOIN Scheduled_Collection sc ON sc.request_id = r.request_id
              WHERE r.listing_id = @id
              ORDER BY CASE r.request_status WHEN 'Pending' THEN 0 WHEN 'Accepted' THEN 1 ELSE 2 END,
                       r.request_date DESC",
            r => new RequestView(
                r.GetInt32(0),
                r.GetString(1),
                Opt(r, 2),
                r.GetString(3),
                r.GetDateTime(4),
                Opt(r, 5),
                r.IsDBNull(6) ? (DateTime?)null : r.GetDateTime(6),
                Opt(r, 7)),
            new SqlParameter("@id", Id));

        Timeline = _db.Query(
                @"SELECT s.request_id, s.new_status, s.changed_at, s.note
                  FROM Request_Status_Log s
                  JOIN Collection_Request r ON r.request_id = s.request_id
                  WHERE r.listing_id = @id
                  ORDER BY s.request_id, s.log_no",
                r => new StepView(r.GetInt32(0), r.GetString(1), r.GetDateTime(2), Opt(r, 3)),
                new SqlParameter("@id", Id))
            .GroupBy(x => x.RequestId)
            .ToDictionary(g => g.Key, g => g.ToList());

        return Page();
    }

    public IActionResult OnPostDelete(int id)
    {
        try
        {
            var rows = _db.Execute(
                @"DELETE f
                  FROM Food_Listing f
                  WHERE f.listing_id = @id
                    AND f.provider_id = @p
                    AND f.listing_status <> 'Removed'
                    AND NOT EXISTS (SELECT 1 FROM Collection_Request r WHERE r.listing_id = f.listing_id)",
                new SqlParameter("@id", id),
                new SqlParameter("@p", ProviderId));

            if (rows > 0)
            {
                TempData["Success"] = "The listing was deleted.";
                return RedirectToPage("Index");
            }
            TempData["Error"] = "This listing cannot be deleted. It has requests, was removed by an admin, or no longer exists.";
        }
        catch (SqlException ex) when (ex.Number == 547)
        {
            TempData["Error"] = "This listing is referenced by other records and cannot be deleted.";
        }
        return RedirectToPage(new { id });
    }

    private static string? Opt(SqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    public Dictionary<int, List<StepView>> Timeline { get; private set; } = new();

    public static string Elapsed(DateTime from, DateTime to)
    {
        var d = (to - from).Duration();
        if (d.TotalMinutes < 1) return "less than a minute";
        if (d.TotalMinutes < 60) return $"{(int)d.TotalMinutes} min";
        if (d.TotalHours < 24)
        {
            var h = (int)d.TotalHours;
            return d.Minutes == 0 ? $"{h} h" : $"{h} h {d.Minutes} min";
        }
        var days = (int)d.TotalDays;
        var unit = days == 1 ? "1 day" : $"{days} days";
        return d.Hours == 0 ? unit : $"{unit} {d.Hours} h";
    }

    public static string Stamp(DateTime value, DateTime now)
    {
        var format = value.Year == now.Year ? "ddd d MMM, HH:mm" : "ddd d MMM yyyy, HH:mm";
        return value.ToString(format, CultureInfo.InvariantCulture);
    }

    public static string Qty(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    public static string UnitLabel(decimal quantity, string unit) => quantity == 1 || unit == "kg" ? unit : unit == "box" ? "boxes" : unit + "s";

    public static string Relative(DateTime when, DateTime now)
    {
        var diff = when - now;
        var abs = diff.Duration();
        if (abs.TotalMinutes < 1) return "now";
        string span;
        if (abs.TotalMinutes < 60)
        {
            span = $"{(int)abs.TotalMinutes} min";
        }
        else if (abs.TotalHours < 24)
        {
            var hours = (int)abs.TotalHours;
            span = abs.Minutes == 0 ? $"{hours} h" : $"{hours} h {abs.Minutes} min";
        }
        else
        {
            var days = (int)abs.TotalDays;
            span = days == 1 ? "1 day" : $"{days} days";
        }
        return diff > TimeSpan.Zero ? "in " + span : span + " ago";
    }

    public record ListingView(
        string Title,
        string? Description,
        string Status,
        DateTime Start,
        DateTime End,
        DateTime Expiry,
        string? Storage,
        DateTime Created,
        string LocationName,
        string Street,
        string Area,
        string City,
        string? AccessNotes,
        string? RemovalReason,
        DateTime? RemovalDate,
        string? RemovedBy,
        DateTime Now)
    {
        public bool PastExpiry => Status == "Available" && Expiry < Now;
    }

    public record ItemView(int No, string Name, decimal Quantity, string Unit, string Category, string? Allergens);

    public record StepView(int RequestId, string Status, DateTime At, string? Note);

    public record RequestView(
        int Id,
        string Recipient,
        string? Contact,
        string Status,
        DateTime Requested,
        string? Message,
        DateTime? Scheduled,
        string? CollectionStatus);
}