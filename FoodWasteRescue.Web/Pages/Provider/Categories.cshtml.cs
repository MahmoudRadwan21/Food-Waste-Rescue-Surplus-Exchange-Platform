using System.ComponentModel.DataAnnotations;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Provider;

public class CategoriesModel : PageModel
{
    private readonly Database _db;

    public CategoriesModel(Database db)
    {
        _db = db;
    }

    public List<CategoryRow> Categories { get; private set; } = new();

    [BindProperty(SupportsGet = true)]
    public int? EditId { get; set; }

    [BindProperty]
    public int? Id { get; set; }

    [BindProperty]
    [Required(ErrorMessage = "Enter the category name.")]
    [StringLength(80, ErrorMessage = "The name can be at most 80 characters.")]
    public string Name { get; set; } = "";

    [BindProperty]
    [StringLength(255, ErrorMessage = "The description can be at most 255 characters.")]
    public string? Description { get; set; }

    public void OnGet()
    {
        Load();
        if (EditId is int editId)
        {
            var row = Categories.FirstOrDefault(c => c.Id == editId);
            if (row is not null)
            {
                Id = row.Id;
                Name = row.Name;
                Description = row.Description;
            }
        }
    }

    public IActionResult OnPostSave()
    {
        if (ModelState.IsValid
            && _db.Scalar<int>(
                "SELECT COUNT(*) FROM Food_Category WHERE category_name = @n AND category_id <> @id",
                new SqlParameter("@n", Name.Trim()),
                new SqlParameter("@id", Id ?? 0)) > 0)
        {
            ModelState.AddModelError(nameof(Name), "A category with this name already exists.");
        }

        if (!ModelState.IsValid)
        {
            Load();
            return Page();
        }

        object description = string.IsNullOrWhiteSpace(Description) ? DBNull.Value : Description.Trim();

        try
        {
            if (Id is null)
            {
                _db.Execute(
                    "INSERT INTO Food_Category (category_name, description) VALUES (@n, @d)",
                    new SqlParameter("@n", Name.Trim()),
                    new SqlParameter("@d", description));
                TempData["Success"] = $"Category '{Name.Trim()}' was added.";
            }
            else
            {
                var rows = _db.Execute(
                    "UPDATE Food_Category SET category_name = @n, description = @d WHERE category_id = @id",
                    new SqlParameter("@n", Name.Trim()),
                    new SqlParameter("@d", description),
                    new SqlParameter("@id", Id.Value));
                if (rows == 0)
                    TempData["Error"] = "That category no longer exists.";
                else
                    TempData["Success"] = $"Category '{Name.Trim()}' was updated.";
            }
        }
        catch (SqlException ex) when (ex.Number is 2627 or 2601)
        {
            ModelState.AddModelError(nameof(Name), "A category with this name already exists.");
            Load();
            return Page();
        }

        return RedirectToPage();
    }

    public IActionResult OnPostDelete(int id)
    {
        var used = _db.Scalar<int>(
            "SELECT COUNT(*) FROM Listing_Food_Item WHERE category_id = @id",
            new SqlParameter("@id", id));

        if (used > 0)
        {
            TempData["Error"] = "This category is used by listing items, so it cannot be deleted.";
            return RedirectToPage();
        }

        try
        {
            var rows = _db.Execute(
                "DELETE FROM Food_Category WHERE category_id = @id",
                new SqlParameter("@id", id));
            if (rows > 0)
                TempData["Success"] = "The category was deleted.";
        }
        catch (SqlException ex) when (ex.Number == 547)
        {
            TempData["Error"] = "This category is in use and cannot be deleted.";
        }

        return RedirectToPage();
    }

    private void Load()
    {
        const string sql = @"
SELECT c.category_id, c.category_name, c.description, COUNT(i.item_no) AS item_count
FROM Food_Category c
LEFT JOIN Listing_Food_Item i ON i.category_id = c.category_id
GROUP BY c.category_id, c.category_name, c.description
ORDER BY CASE WHEN c.category_name = N'Other' THEN 1 ELSE 0 END, c.category_name";

        Categories = _db.Query(
            sql,
            r => new CategoryRow(
                r.GetInt32(0),
                r.GetString(1),
                r.IsDBNull(2) ? null : r.GetString(2),
                r.GetInt32(3)));
    }

    public record CategoryRow(int Id, string Name, string? Description, int ItemCount);
}
