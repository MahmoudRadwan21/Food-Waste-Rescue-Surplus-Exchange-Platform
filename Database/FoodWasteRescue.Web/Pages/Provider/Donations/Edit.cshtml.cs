using System.Security.Claims;
using System.Text;
using System.ComponentModel.DataAnnotations;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Provider.Donations;

public class EditModel : PageModel
{
    private const int MaxItems = 50;
    private static readonly string[] Units = { "kg", "piece", "box", "liter", "meal" };
    private static readonly string[] Storage = { "Room temperature", "Refrigerated", "Frozen" };

    private readonly Database _db;

    public EditModel(Database db)
    {
        _db = db;
    }

    private int ProviderId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public IReadOnlyList<string> UnitList => Units;
    public IEnumerable<SelectListItem> StorageOptions => Storage.Select(s => new SelectListItem(s, s));
    public List<SelectListItem> LocationOptions { get; private set; } = new();
    public List<SelectListItem> CategoryOptions { get; private set; } = new();

    private int? _waiting;
    public int WaitingRequests => _waiting ??= _db.Query(
        "SELECT COUNT(*) FROM Collection_Request WHERE listing_id = @id AND request_status = 'Pending'",
        r => r.GetInt32(0),
        new SqlParameter("@id", Id)).FirstOrDefault();

    [BindProperty(SupportsGet = true)]
    public int Id { get; set; }

    [BindProperty]
    [Required(ErrorMessage = "Enter a title for the listing.")]
    [StringLength(150, ErrorMessage = "The title can be at most 150 characters.")]
    public string Title { get; set; } = "";

    [BindProperty]
    [StringLength(500, ErrorMessage = "The description can be at most 500 characters.")]
    public string? Description { get; set; }

    [BindProperty]
    [Required(ErrorMessage = "Choose a pickup location.")]
    public int? LocationId { get; set; }

    [BindProperty]
    [Required(ErrorMessage = "Choose how the food is stored.")]
    public string? StorageConditions { get; set; }

    [BindProperty]
    [Required(ErrorMessage = "Enter when pickup starts.")]
    public DateTime? PickupStart { get; set; }

    [BindProperty]
    [Required(ErrorMessage = "Enter when pickup ends.")]
    public DateTime? PickupEnd { get; set; }

    [BindProperty]
    [Required(ErrorMessage = "Enter the expiry date.")]
    public DateTime? Expiry { get; set; }

    [BindProperty]
    public List<ListingItemInput> Items { get; set; } = new();

    private record ListingHeader(
        string Title, string? Description, int LocationId, string? Storage,
        DateTime Start, DateTime End, DateTime Expiry, string Status);

    public IActionResult OnGet()
    {
        LoadLists();

        var header = _db.Query(
            "SELECT title, description, location_id, storage_conditions, pickup_window_start, pickup_window_end, expiry_date, listing_status " +
            "FROM Food_Listing WHERE listing_id = @id AND provider_id = @p",
            r => new ListingHeader(
                r.GetString(0),
                r.IsDBNull(1) ? null : r.GetString(1),
                r.GetInt32(2),
                r.IsDBNull(3) ? null : r.GetString(3),
                r.GetDateTime(4),
                r.GetDateTime(5),
                r.GetDateTime(6),
                r.GetString(7)),
            new SqlParameter("@id", Id),
            new SqlParameter("@p", ProviderId)).FirstOrDefault();

        if (header is null)
        {
            return NotFound();
        }

        if (header.Status != "Available")
        {
            TempData["Error"] = $"This listing is {header.Status} and can no longer be edited.";
            return RedirectToPage("Index");
        }

        Title = header.Title;
        Description = header.Description;
        LocationId = header.LocationId;
        StorageConditions = header.Storage;
        PickupStart = header.Start;
        PickupEnd = header.End;
        Expiry = header.Expiry;

        Items = _db.Query(
            "SELECT item_name, quantity, unit, allergen_notes, category_id FROM Listing_Food_Item WHERE listing_id = @id ORDER BY item_no",
            r => new ListingItemInput
            {
                ItemName = r.GetString(0),
                Quantity = r.GetDecimal(1),
                Unit = r.GetString(2),
                AllergenNotes = r.IsDBNull(3) ? null : r.GetString(3),
                CategoryId = r.GetInt32(4)
            },
            new SqlParameter("@id", Id));

        if (Items.Count == 0)
        {
            Items.Add(new ListingItemInput());
        }
        return Page();
    }

    public IActionResult OnPost()
    {
        LoadLists();

        Validate();
        if (!ModelState.IsValid)
        {
            if (Items.Count == 0)
            {
                Items.Add(new ListingItemInput());
            }
            return Page();
        }

        var sql = new StringBuilder();
        var ps = new List<SqlParameter>
        {
            new("@id", Id),
            new("@title", Title),
            new("@desc", (object?)Description ?? DBNull.Value),
            new("@ws", PickupStart!.Value),
            new("@we", PickupEnd!.Value),
            new("@exp", Expiry!.Value),
            new("@storage", StorageConditions!),
            new("@pid", ProviderId),
            new("@loc", LocationId!.Value)
        };

        sql.Append("SET XACT_ABORT ON; BEGIN TRANSACTION; ");
        sql.Append("UPDATE Food_Listing SET title = @title, description = @desc, pickup_window_start = @ws, pickup_window_end = @we, expiry_date = @exp, storage_conditions = @storage, location_id = @loc ");
        sql.Append("WHERE listing_id = @id AND provider_id = @pid AND listing_status = 'Available' ");
        sql.Append("AND EXISTS (SELECT 1 FROM Pickup_Location WHERE location_id = @loc AND provider_id = @pid); ");
        sql.Append("IF @@ROWCOUNT = 0 BEGIN ROLLBACK TRANSACTION; SELECT 0; RETURN; END; ");
        sql.Append("DELETE FROM Listing_Food_Item WHERE listing_id = @id; ");

        for (var i = 0; i < Items.Count; i++)
        {
            var it = Items[i];
            sql.Append($"INSERT INTO Listing_Food_Item (listing_id, item_no, item_name, quantity, unit, allergen_notes, category_id) VALUES (@id, {i + 1}, @n{i}, @q{i}, @u{i}, @a{i}, @c{i}); ");
            ps.Add(new SqlParameter($"@n{i}", it.ItemName!));
            ps.Add(new SqlParameter($"@q{i}", it.Quantity!.Value));
            ps.Add(new SqlParameter($"@u{i}", it.Unit!));
            ps.Add(new SqlParameter($"@a{i}", (object?)it.AllergenNotes ?? DBNull.Value));
            ps.Add(new SqlParameter($"@c{i}", it.CategoryId!.Value));
        }

        sql.Append("COMMIT TRANSACTION; SELECT 1;");

        try
        {
            var ok = _db.Scalar<int>(sql.ToString(), ps.ToArray());
            if (ok != 1)
            {
                TempData["Error"] = "This listing can no longer be edited. It may have been reserved or removed.";
                return RedirectToPage("Index");
            }
        }
        catch (SqlException ex) when (ex.Number == 547)
        {
            ModelState.AddModelError(string.Empty, "The database rejected one of the values. Check the dates, the quantities and the categories.");
            return Page();
        }

        TempData["Success"] = "The listing was updated.";
        return RedirectToPage("Index");
    }

    private void Validate()
    {
        var now = DateTime.Now;

        if (LocationId is int loc && !LocationOptions.Any(o => o.Value == loc.ToString()))
        {
            ModelState.AddModelError(nameof(LocationId), "Choose one of your pickup locations.");
        }

        if (StorageConditions is not null && !Storage.Contains(StorageConditions))
        {
            ModelState.AddModelError(nameof(StorageConditions), "Choose a valid storage condition.");
        }

        if (PickupStart is DateTime start && PickupEnd is DateTime end)
        {
            if (end <= start)
            {
                ModelState.AddModelError(nameof(PickupEnd), "Pickup must end after it starts.");
            }
            else if (end <= now)
            {
                ModelState.AddModelError(nameof(PickupEnd), "The pickup window must end in the future.");
            }
        }

        if (Expiry is DateTime expiry)
        {
            if (expiry <= now)
            {
                ModelState.AddModelError(nameof(Expiry), "The expiry date must be in the future.");
            }
            else if (PickupEnd is DateTime pickupEnd && pickupEnd > expiry)
            {
                ModelState.AddModelError(nameof(PickupEnd), "Pickup must end before the food expires.");
            }
        }

        if (Items.Count == 0)
        {
            ModelState.AddModelError(string.Empty, "Add at least one item.");
        }
        else if (Items.Count > MaxItems)
        {
            ModelState.AddModelError(string.Empty, $"A listing can have at most {MaxItems} items.");
        }

        for (var i = 0; i < Items.Count; i++)
        {
            var it = Items[i];
            var key = $"Items[{i}]";

            if (it.Quantity is decimal q)
            {
                if (q <= 0)
                {
                    ModelState.AddModelError($"{key}.Quantity", "The quantity must be greater than zero.");
                }
                else if (q > 99999999.99m)
                {
                    ModelState.AddModelError($"{key}.Quantity", "The quantity is too large.");
                }
                else if (decimal.Round(q, 2) != q)
                {
                    ModelState.AddModelError($"{key}.Quantity", "Use at most two decimal places.");
                }
            }

            if (it.Unit is not null && !Units.Contains(it.Unit))
            {
                ModelState.AddModelError($"{key}.Unit", "Choose a valid unit.");
            }

            if (it.CategoryId is int c && !CategoryOptions.Any(o => o.Value == c.ToString()))
            {
                ModelState.AddModelError($"{key}.CategoryId", "Choose a valid category.");
            }
        }
    }

    private void LoadLists()
    {
        LocationOptions = _db.Query(
            "SELECT location_id, location_name, street, area FROM Pickup_Location WHERE provider_id = @p ORDER BY location_name",
            r => new SelectListItem($"{r.GetString(1)} ({r.GetString(2)}, {r.GetString(3)})", r.GetInt32(0).ToString()),
            new SqlParameter("@p", ProviderId));

        CategoryOptions = _db.Query(
            "SELECT category_id, category_name FROM Food_Category ORDER BY CASE WHEN category_name = N'Other' THEN 1 ELSE 0 END, category_name",
            r => new SelectListItem(r.GetString(1), r.GetInt32(0).ToString()));
    }
}
