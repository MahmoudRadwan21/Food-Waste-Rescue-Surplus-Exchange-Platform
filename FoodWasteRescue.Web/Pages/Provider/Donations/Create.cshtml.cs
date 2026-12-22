using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Provider.Donations;

public class ListingItemInput
{
    [Required(ErrorMessage = "Enter the item name.")]
    [StringLength(120, ErrorMessage = "The item name can be at most 120 characters.")]
    public string? ItemName { get; set; }

    [Required(ErrorMessage = "Enter the quantity.")]
    public decimal? Quantity { get; set; }

    [Required(ErrorMessage = "Choose a unit.")]
    public string? Unit { get; set; }

    [Required(ErrorMessage = "Choose a category.")]
    public int? CategoryId { get; set; }

    [StringLength(255, ErrorMessage = "The allergen notes can be at most 255 characters.")]
    public string? AllergenNotes { get; set; }
}

public class CreateModel : PageModel
{
    private const int MaxItems = 50;
    private static readonly string[] Units = { "kg", "piece", "box", "liter", "meal" };
    private static readonly string[] Storage = { "Room temperature", "Refrigerated", "Frozen" };

    private readonly Database _db;

    public CreateModel(Database db)
    {
        _db = db;
    }

    private int ProviderId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public IReadOnlyList<string> UnitList => Units;
    public IEnumerable<SelectListItem> StorageOptions => Storage.Select(s => new SelectListItem(s, s));
    public List<SelectListItem> LocationOptions { get; private set; } = new();
    public List<SelectListItem> CategoryOptions { get; private set; } = new();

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

    public void OnGet(int? copyFrom)
    {
        LoadLists();

        var now = DateTime.Now.AddHours(1);
        var start = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0);
        PickupStart = start;
        PickupEnd = start.AddHours(4);
        Expiry = start.AddDays(1);

        if (LocationOptions.Count == 1)
        {
            LocationId = int.Parse(LocationOptions[0].Value);
        }
        if (copyFrom is int source)
        {
            CopyListing(source);
        }
        if (Items.Count == 0)
        {
            Items.Add(new ListingItemInput());
        }
    }

    public IActionResult OnPost()
    {
        LoadLists();

        if (LocationOptions.Count == 0)
        {
            ModelState.AddModelError(string.Empty, "Add a pickup location before you add a listing.");
            return Page();
        }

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
        sql.Append("INSERT INTO Food_Listing (title, description, pickup_window_start, pickup_window_end, expiry_date, storage_conditions, provider_id, location_id) ");
        sql.Append("SELECT @title, @desc, @ws, @we, @exp, @storage, @pid, location_id FROM Pickup_Location WHERE location_id = @loc AND provider_id = @pid; ");
        sql.Append("IF @@ROWCOUNT = 0 BEGIN ROLLBACK TRANSACTION; SELECT 0; RETURN; END; ");
        sql.Append("DECLARE @id INT = SCOPE_IDENTITY(); ");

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

        sql.Append("COMMIT TRANSACTION; SELECT @id;");

        try
        {
            var newId = _db.Scalar<int>(sql.ToString(), ps.ToArray());
            if (newId <= 0)
            {
                ModelState.AddModelError(nameof(LocationId), "Choose one of your pickup locations.");
                return Page();
            }
        }
        catch (SqlException ex) when (ex.Number == 547)
        {
            ModelState.AddModelError(string.Empty, "The database rejected one of the values. Check the dates, the quantities and the categories.");
            return Page();
        }

        TempData["Success"] = "The listing was added.";
        return RedirectToPage("Index");
    }

    private void CopyListing(int id)
    {
        var found = _db.Query(
            "SELECT title, description, location_id, storage_conditions FROM Food_Listing WHERE listing_id = @id AND provider_id = @p AND listing_status <> 'Removed'",
            r => new
            {
                Title = r.GetString(0),
                Description = r.IsDBNull(1) ? null : r.GetString(1),
                LocationId = r.GetInt32(2),
                Stored = r.IsDBNull(3) ? null : r.GetString(3)
            },
            new SqlParameter("@id", id),
            new SqlParameter("@p", ProviderId));
        if (found.Count == 0)
        {
            return;
        }
        var head = found[0];
        Title = head.Title;
        Description = head.Description;
        if (head.Stored is not null && Storage.Contains(head.Stored))
        {
            StorageConditions = head.Stored;
        }
        if (LocationOptions.Any(o => o.Value == head.LocationId.ToString()))
        {
            LocationId = head.LocationId;
        }
        Items = _db.Query(
            "SELECT item_name, quantity, unit, allergen_notes, category_id FROM Listing_Food_Item WHERE listing_id = @id ORDER BY item_no",
            r => new ListingItemInput
            {
                ItemName = r.GetString(0),
                Quantity = r.GetDecimal(1),
                Unit = r.GetString(2),
                AllergenNotes = r.IsDBNull(3) ? null : r.GetString(3),
                CategoryId = r.IsDBNull(4) ? (int?)null : r.GetInt32(4)
            },
            new SqlParameter("@id", id));
        TempData["Success"] = $"Copied from \"{head.Title}\". Check the times, then publish.";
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

        if (PickupStart is DateTime pickupStart && pickupStart < now.AddMinutes(-1))
        {
            ModelState.AddModelError(nameof(PickupStart), "Pickup can't start in the past.");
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