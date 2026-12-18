using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Provider;

public class LocationsModel : PageModel
{
    private readonly Database _db;

    public LocationsModel(Database db)
    {
        _db = db;
    }

    private int ProviderId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public List<LocationRow> Locations { get; private set; } = new();

    [BindProperty(SupportsGet = true)]
    public int? EditId { get; set; }

    [BindProperty]
    public int? Id { get; set; }

    [BindProperty]
    [Required(ErrorMessage = "Enter the location name.")]
    [StringLength(100, ErrorMessage = "The name can be at most 100 characters.")]
    public string LocationName { get; set; } = "";

    [BindProperty]
    [Required(ErrorMessage = "Enter the street.")]
    [StringLength(150, ErrorMessage = "The street can be at most 150 characters.")]
    public string Street { get; set; } = "";

    [BindProperty]
    [Required(ErrorMessage = "Enter the area.")]
    [StringLength(80, ErrorMessage = "The area can be at most 80 characters.")]
    public string Area { get; set; } = "";

    [BindProperty]
    [Required(ErrorMessage = "Enter the city.")]
    [StringLength(80, ErrorMessage = "The city can be at most 80 characters.")]
    public string City { get; set; } = "";

    [BindProperty]
    [StringLength(255, ErrorMessage = "The access notes can be at most 255 characters.")]
    public string? AccessNotes { get; set; }

    public void OnGet()
    {
        Load();
        if (EditId is int editId)
        {
            var row = Locations.FirstOrDefault(l => l.Id == editId);
            if (row is not null)
            {
                Id = row.Id;
                LocationName = row.Name;
                Street = row.Street;
                Area = row.Area;
                City = row.City;
                AccessNotes = row.AccessNotes;
            }
        }
    }

    public IActionResult OnPostSave()
    {
        var pid = ProviderId;

        if (ModelState.IsValid
            && _db.Scalar<int>(
                "SELECT COUNT(*) FROM Pickup_Location WHERE provider_id = @p AND location_name = @n AND location_id <> @id",
                new SqlParameter("@p", pid),
                new SqlParameter("@n", LocationName.Trim()),
                new SqlParameter("@id", Id ?? 0)) > 0)
        {
            ModelState.AddModelError(nameof(LocationName), "You already have a location with this name.");
        }

        if (!ModelState.IsValid)
        {
            Load();
            return Page();
        }

        object notes = string.IsNullOrWhiteSpace(AccessNotes) ? DBNull.Value : AccessNotes.Trim();

        if (Id is null)
        {
            _db.Execute(
                @"INSERT INTO Pickup_Location (location_name, street, area, city, access_notes, provider_id)
                  VALUES (@n, @s, @a, @c, @notes, @p)",
                new SqlParameter("@n", LocationName.Trim()),
                new SqlParameter("@s", Street.Trim()),
                new SqlParameter("@a", Area.Trim()),
                new SqlParameter("@c", City.Trim()),
                new SqlParameter("@notes", notes),
                new SqlParameter("@p", pid));
            TempData["Success"] = $"Location '{LocationName.Trim()}' was added.";
        }
        else
        {
            var rows = _db.Execute(
                @"UPDATE Pickup_Location
                  SET location_name = @n, street = @s, area = @a, city = @c, access_notes = @notes
                  WHERE location_id = @id AND provider_id = @p",
                new SqlParameter("@n", LocationName.Trim()),
                new SqlParameter("@s", Street.Trim()),
                new SqlParameter("@a", Area.Trim()),
                new SqlParameter("@c", City.Trim()),
                new SqlParameter("@notes", notes),
                new SqlParameter("@id", Id.Value),
                new SqlParameter("@p", pid));
            if (rows == 0)
                TempData["Error"] = "That location no longer exists.";
            else
                TempData["Success"] = $"Location '{LocationName.Trim()}' was updated.";
        }
        return RedirectToPage();
    }

    public IActionResult OnPostDelete(int id)
    {
        var pid = ProviderId;

        var used = _db.Scalar<int>(
            @"SELECT COUNT(*) FROM Food_Listing f
              JOIN Pickup_Location l ON l.location_id = f.location_id
              WHERE f.location_id = @id AND l.provider_id = @p",
            new SqlParameter("@id", id),
            new SqlParameter("@p", pid));
        if (used > 0)
        {
            TempData["Error"] = "This location is used by your listings, so it cannot be deleted.";
            return RedirectToPage();
        }

        try
        {
            var rows = _db.Execute(
                "DELETE FROM Pickup_Location WHERE location_id = @id AND provider_id = @p",
                new SqlParameter("@id", id),
                new SqlParameter("@p", pid));
            if (rows > 0)
                TempData["Success"] = "The location was deleted.";
            else
                TempData["Error"] = "That location no longer exists.";
        }
        catch (SqlException ex) when (ex.Number == 547)
        {
            TempData["Error"] = "This location is in use and cannot be deleted.";
        }
        return RedirectToPage();
    }

    private void Load()
    {
        const string sql = @"
SELECT l.location_id, l.location_name, l.street, l.area, l.city, l.access_notes, COUNT(f.listing_id) AS listing_count
FROM Pickup_Location l
LEFT JOIN Food_Listing f ON f.location_id = l.location_id
WHERE l.provider_id = @p
GROUP BY l.location_id, l.location_name, l.street, l.area, l.city, l.access_notes
ORDER BY l.location_name";
        Locations = _db.Query(
            sql,
            r => new LocationRow(
                r.GetInt32(0),
                r.GetString(1),
                r.GetString(2),
                r.GetString(3),
                r.GetString(4),
                r.IsDBNull(5) ? null : r.GetString(5),
                r.GetInt32(6)),
            new SqlParameter("@p", ProviderId));
    }

    public record LocationRow(int Id, string Name, string Street, string Area, string City, string? AccessNotes, int ListingCount);
}
