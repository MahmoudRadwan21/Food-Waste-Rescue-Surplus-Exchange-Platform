using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Account;

[Authorize]
public class ProfileModel : PageModel
{
    public static readonly string[] ProviderTypes = { "Restaurant", "Supermarket", "Bakery", "Other" };
    public static readonly string[] RecipientTypes = { "Charity", "Food Bank", "Community Organization" };

    private readonly Database _db;

    public ProfileModel(Database db)
    {
        _db = db;
    }

    public string Username { get; private set; } = "";
    public string DisplayName { get; private set; } = "";
    public string AccountEmail { get; private set; } = "";
    public string? AccountPhone { get; private set; }
    public string AccountOrgType { get; private set; } = "";
    public string AccountContact { get; private set; } = "";
    public string Status { get; private set; } = "";
    public string Role { get; private set; } = "";
    public string Number { get; private set; } = "";
    public DateTime CreatedAt { get; private set; }
    public AdminActivity AdminStats { get; private set; } = new(0, 0, 0, 0);
    public ProviderActivity ProviderStats { get; private set; } = new(0, 0, 0, 0);
    public RecipientActivity RecipientStats { get; private set; } = new(0, 0, 0, 0);

    public string Initials
    {
        get
        {
            var src = string.IsNullOrWhiteSpace(DisplayName) ? Username : DisplayName;
            var letters = string.Concat(src.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(s => char.ToUpperInvariant(s[0])));
            return string.IsNullOrEmpty(letters) ? "U" : letters;
        }
    }

    public string TenureText
    {
        get
        {
            var days = (DateTime.Today - CreatedAt.Date).Days;
            if (days < 0) return "";
            if (days == 0) return "Joined today";
            if (days == 1) return "Joined yesterday";
            if (days < 30) return $"Joined {days} days ago";
            var months = days / 30;
            if (months < 12) return $"{months} {(months == 1 ? "month" : "months")} on platform";
            var years = days / 365;
            return $"{years} {(years == 1 ? "year" : "years")} on platform";
        }
    }

    [BindProperty]
    [Required(ErrorMessage = "Enter your email.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(120)]
    public string Email { get; set; } = "";

    [BindProperty]
    [RegularExpression(@"^\+?[0-9\s\-]{7,20}$", ErrorMessage = "Enter a valid phone number.")]
    public string? Phone { get; set; }

    [BindProperty]
    public string? OrgName { get; set; }

    [BindProperty]
    public string? OrgType { get; set; }

    [BindProperty]
    public string? Contact { get; set; }

    [BindProperty]
    public string? Details { get; set; }

    public IActionResult OnGet()
    {
        return LoadDetails(fillForm: true) ? Page() : LocalRedirect("/");
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var userId = CurrentUserId();
        var role = User.FindFirstValue(ClaimTypes.Role) ?? "";

        ValidateDetails(role);

        if (ModelState.IsValid
            && _db.Scalar<int>(
                "SELECT COUNT(*) FROM User_Account WHERE email = @email AND user_id <> @id",
                new SqlParameter("@email", Email.Trim()),
                new SqlParameter("@id", userId)) > 0)
        {
            ModelState.AddModelError(nameof(Email), "This email is already used by another account.");
        }

        if (!ModelState.IsValid)
        {
            return LoadDetails(fillForm: false) ? Page() : LocalRedirect("/");
        }

        var phone = string.IsNullOrWhiteSpace(Phone) ? (object)DBNull.Value : Phone.Trim();
        var details = string.IsNullOrWhiteSpace(Details) ? (object)DBNull.Value : Details.Trim();

        var detailsSql = role switch
        {
            "Provider" => "UPDATE Food_Provider SET business_name = @name, business_type = @type, description = @details WHERE user_id = @id;",
            "Recipient" => "UPDATE Recipient_Organization SET organization_name = @name, organization_type = @type, contact_person = @contact, capacity_description = @details WHERE user_id = @id;",
            "Administrator" => "UPDATE Administrator SET full_name = @name WHERE user_id = @id;",
            _ => ""
        };

        var sql = "SET XACT_ABORT ON; BEGIN TRANSACTION; "
                  + "UPDATE User_Account SET email = @email, phone = @phone WHERE user_id = @id; "
                  + detailsSql
                  + " COMMIT;";

        _db.Execute(
            sql,
            new SqlParameter("@email", Email.Trim()),
            new SqlParameter("@phone", phone),
            new SqlParameter("@name", (object?)OrgName ?? DBNull.Value),
            new SqlParameter("@type", (object?)OrgType ?? DBNull.Value),
            new SqlParameter("@contact", (object?)Contact ?? DBNull.Value),
            new SqlParameter("@details", details),
            new SqlParameter("@id", userId));

        if (!string.IsNullOrWhiteSpace(OrgName) && User.Identity is ClaimsIdentity existing)
        {
            var claims = existing.Claims
                .Where(c => c.Type != ClaimTypes.Name)
                .Append(new Claim(ClaimTypes.Name, OrgName))
                .ToList();
            var updated = new ClaimsIdentity(claims, existing.AuthenticationType, existing.NameClaimType, existing.RoleClaimType);
            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(updated));
        }

        TempData["Success"] = "Your profile was updated.";
        return RedirectToPage();
    }

    private int CurrentUserId()
    {
        return int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    }

    private void ValidateDetails(string role)
    {
        OrgName = OrgName?.Trim();
        Contact = Contact?.Trim();
        Details = Details?.Trim();

        switch (role)
        {
            case "Provider":
                CheckText(nameof(OrgName), OrgName, 100, "Enter the business name.", true);
                CheckType(ProviderTypes, "Choose the business type.");
                CheckText(nameof(Details), Details, 500, "", false);
                break;
            case "Recipient":
                CheckText(nameof(OrgName), OrgName, 120, "Enter the organization name.", true);
                CheckType(RecipientTypes, "Choose the organization type.");
                CheckText(nameof(Contact), Contact, 100, "Enter the contact person.", true);
                CheckText(nameof(Details), Details, 500, "", false);
                break;
            case "Administrator":
                CheckText(nameof(OrgName), OrgName, 100, "Enter your full name.", true);
                break;
        }
    }

    private void CheckText(string field, string? value, int max, string requiredMessage, bool required)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            if (required)
                ModelState.AddModelError(field, requiredMessage);
        }
        else if (value.Length > max)
        {
            ModelState.AddModelError(field, $"Use at most {max} characters.");
        }
    }

    private void CheckType(string[] allowed, string message)
    {
        if (OrgType is null || !allowed.Contains(OrgType))
            ModelState.AddModelError(nameof(OrgType), message);
    }

    private bool LoadDetails(bool fillForm)
    {
        const string sql = @"
SELECT u.username, u.email, u.phone, u.account_status, u.created_at,
       COALESCE(a.full_name, p.business_name, r.organization_name) AS display_name
FROM User_Account u
LEFT JOIN Administrator a ON a.user_id = u.user_id
LEFT JOIN Food_Provider p ON p.user_id = u.user_id
LEFT JOIN Recipient_Organization r ON r.user_id = u.user_id
WHERE u.user_id = @id";

        var userId = CurrentUserId();
        var row = _db.Query(
            sql,
            r => new ProfileRow(
                r.GetString(0),
                r.GetString(1),
                r.IsDBNull(2) ? null : r.GetString(2),
                r.GetString(3),
                r.GetDateTime(4),
                r.IsDBNull(5) ? "" : r.GetString(5)),
            new SqlParameter("@id", userId)).FirstOrDefault();

        if (row is null)
            return false;

        Username = row.Username;
        AccountEmail = row.Email;
        AccountPhone = row.Phone;
        Status = row.Status;
        CreatedAt = row.CreatedAt;
        DisplayName = row.DisplayName;
        Role = User.FindFirstValue(ClaimTypes.Role) ?? "";

        if (fillForm)
        {
            Email = row.Email;
            Phone = row.Phone;
        }

        LoadOrganization(fillForm);

        if (Role == "Administrator")
        {
            AdminStats = _db.Query(@"
SELECT
 (SELECT COUNT(*) FROM User_Account WHERE approved_by = @id),
 (SELECT COUNT(*) FROM User_Complaint WHERE resolved_by = @id AND complaint_status IN ('Resolved', 'Dismissed')),
 (SELECT COUNT(*) FROM User_Complaint WHERE complaint_status IN ('Open', 'Under Review')),
 (SELECT COUNT(*) FROM Food_Listing WHERE listing_status = 'Available' AND expiry_date >= SYSDATETIME())",
                r => new AdminActivity(r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3)),
                new SqlParameter("@id", userId)).First();
        }
        else if (Role == "Provider")
        {
            ProviderStats = _db.Query(@"
SELECT
 (SELECT COUNT(*) FROM Food_Listing WHERE provider_id = @id AND listing_status = 'Available' AND expiry_date >= SYSDATETIME()),
 (SELECT COUNT(*) FROM Food_Listing WHERE provider_id = @id),
 (SELECT COUNT(*) FROM Scheduled_Collection c
    JOIN Collection_Request r ON r.request_id = c.request_id
    JOIN Food_Listing l ON l.listing_id = r.listing_id
  WHERE l.provider_id = @id AND c.collection_status = 'Completed'),
 (SELECT COUNT(*) FROM Pickup_Location WHERE provider_id = @id)",
                r => new ProviderActivity(r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3)),
                new SqlParameter("@id", userId)).First();
        }
        else if (Role == "Recipient")
        {
            RecipientStats = _db.Query(@"
SELECT
 (SELECT COUNT(*) FROM Collection_Request WHERE recipient_id = @id),
 (SELECT COUNT(*) FROM Scheduled_Collection c
    JOIN Collection_Request r ON r.request_id = c.request_id
  WHERE r.recipient_id = @id AND c.collection_status = 'Completed'),
 (SELECT COUNT(DISTINCT l.provider_id) FROM Scheduled_Collection c
    JOIN Collection_Request r ON r.request_id = c.request_id
    JOIN Food_Listing l ON l.listing_id = r.listing_id
  WHERE r.recipient_id = @id AND c.collection_status = 'Completed'),
 (SELECT COUNT(*) FROM Collection_Feedback f
    JOIN Scheduled_Collection c ON c.collection_id = f.collection_id
    JOIN Collection_Request r ON r.request_id = c.request_id
  WHERE r.recipient_id = @id)",
                r => new RecipientActivity(r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3)),
                new SqlParameter("@id", userId)).First();
        }

        return true;
    }

    private void LoadOrganization(bool fillForm)
    {
        OrgRow? org = null;
        var id = new SqlParameter("@id", CurrentUserId());

        if (Role == "Provider")
        {
            org = _db.Query(
                "SELECT business_name, business_type, license_number, ISNULL(description, N'') FROM Food_Provider WHERE user_id = @id",
                r => new OrgRow(r.GetString(0), r.GetString(1), r.GetString(2), "", r.GetString(3)),
                id).FirstOrDefault();
        }
        else if (Role == "Recipient")
        {
            org = _db.Query(
                "SELECT organization_name, organization_type, registration_number, contact_person, ISNULL(capacity_description, N'') FROM Recipient_Organization WHERE user_id = @id",
                r => new OrgRow(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4)),
                id).FirstOrDefault();
        }
        else if (Role == "Administrator")
        {
            org = _db.Query(
                "SELECT full_name FROM Administrator WHERE user_id = @id",
                r => new OrgRow(r.GetString(0), "", "", "", ""),
                id).FirstOrDefault();
        }

        if (org is null)
            return;

        Number = org.Number;
        AccountOrgType = org.Type;
        AccountContact = org.Contact;

        if (fillForm)
        {
            OrgName = org.Name;
            OrgType = org.Type;
            Contact = org.Contact;
            Details = org.Details;
        }
    }

    public record AdminActivity(int AccountsReviewed, int ComplaintsResolved, int OpenComplaints, int ActiveListings);

    public record ProviderActivity(int ActiveListings, int TotalListings, int CompletedPickups, int Locations);

    public record RecipientActivity(int TotalRequests, int CompletedPickups, int ProvidersWorkedWith, int FeedbackCount);

    private record ProfileRow(string Username, string Email, string? Phone, string Status, DateTime CreatedAt, string DisplayName);

    private record OrgRow(string Name, string Type, string Number, string Contact, string Details);
}
