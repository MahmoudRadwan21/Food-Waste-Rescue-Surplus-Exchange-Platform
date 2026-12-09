using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages;

public class DbTestModel : PageModel
{
    private readonly Database _db;

    public DbTestModel(Database db)
    {
        _db = db;
    }

    public int TableCount { get; set; }
    public int UserAccountColumns { get; set; }
    public List<string> TableNames { get; set; } = new();
    public string? ErrorMessage { get; set; }

    public void OnGet()
    {
        try
        {
            TableCount = _db.Scalar<int>("SELECT COUNT(*) FROM sys.tables");

            TableNames = _db.Query("SELECT name FROM sys.tables ORDER BY name", r => r.GetString(0));

            UserAccountColumns = _db.Scalar<int>(
                "SELECT COUNT(*) FROM sys.columns WHERE object_id = OBJECT_ID(@table)",
                new SqlParameter("@table", "User_Account"));
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
    }
}