using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FoodWasteRescue.Web.Pages;

public class IndexModel : PageModel
{
    private readonly Database _db;

    public IndexModel(Database db)
    {
        _db = db;
    }

    public int ProviderCount { get; private set; }
    public int RecipientCount { get; private set; }
    public int AvailableListings { get; private set; }

    public void OnGet()
    {
        ProviderCount = _db.Scalar<int>(
            "SELECT COUNT(*) FROM Food_Provider p JOIN User_Account u ON u.user_id = p.user_id WHERE u.account_status = 'Active'");

        RecipientCount = _db.Scalar<int>(
            "SELECT COUNT(*) FROM Recipient_Organization r JOIN User_Account u ON u.user_id = r.user_id WHERE u.account_status = 'Active'");

        AvailableListings = _db.Scalar<int>(
            "SELECT COUNT(*) FROM Food_Listing WHERE listing_status = 'Available'");
    }
}