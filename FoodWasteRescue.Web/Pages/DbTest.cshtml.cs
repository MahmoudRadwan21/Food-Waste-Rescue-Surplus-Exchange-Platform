using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages;

public class DbTestModel : PageModel
{
    private readonly IConfiguration _config;

    public DbTestModel(IConfiguration config)
    {
        _config = config;
    }

    public int TableCount { get; set; }
    public string? ErrorMessage { get; set; }

    public void OnGet()
    {
        try
        {
            var connectionString = _config.GetConnectionString("DefaultConnection");
            using var connection = new SqlConnection(connectionString);
            connection.Open();

            using var command = new SqlCommand("SELECT COUNT(*) FROM sys.tables", connection);
            TableCount = (int)command.ExecuteScalar()!;
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
    }
}