using System.ComponentModel.DataAnnotations;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Account;

[BindProperties]
public class RegisterModel : PageModel
{
    private static readonly string[] ProviderTypes = { "Restaurant", "Supermarket", "Bakery", "Other" };
    private static readonly string[] RecipientTypes = { "Charity", "Food Bank", "Community Organization" };

    private readonly Database _db;

    public RegisterModel(Database db)
    {
        _db = db;
    }

    public string AccountType { get; set; } = "Provider";

    [Required(ErrorMessage = "Choose a username.")]
    [RegularExpression(@"^[A-Za-z0-9_.]{3,50}$", ErrorMessage = "Use 3 to 50 letters, numbers, dots or underscores.")]
    public string Username { get; set; } = "";

    [Required(ErrorMessage = "Enter your email.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(120)]
    public string Email { get; set; } = "";

    [RegularExpression(@"^\+?[0-9\s\-]{7,20}$", ErrorMessage = "Enter a valid phone number.")]
    public string? Phone { get; set; }

    [Required(ErrorMessage = "Choose a password.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Password must be at least 8 characters.")]
    [RegularExpression(@"^(?=.*[A-Za-z])(?=.*\d).+$", ErrorMessage = "Password must contain a letter and a number.")]
    public string Password { get; set; } = "";

    [Required(ErrorMessage = "Repeat the password.")]
    [Compare(nameof(Password), ErrorMessage = "Passwords do not match.")]
    public string ConfirmPassword { get; set; } = "";

    [StringLength(100)]
    public string? BusinessName { get; set; }

    public string? BusinessType { get; set; }

    [StringLength(60)]
    public string? LicenseNumber { get; set; }

    [StringLength(500)]
    public string? Description { get; set; }

    [StringLength(120)]
    public string? OrganizationName { get; set; }

    [StringLength(60)]
    public string? RegistrationNumber { get; set; }

    public string? OrganizationType { get; set; }

    [StringLength(100)]
    public string? ContactPerson { get; set; }

    [StringLength(500)]
    public string? CapacityDescription { get; set; }

    public IActionResult OnGet()
    {
        if (User.Identity?.IsAuthenticated == true)
            return LocalRedirect("/");

        return Page();
    }

    public IActionResult OnPost()
    {
        ValidateTypeFields();
        ValidateUniqueness();

        if (!ModelState.IsValid)
            return Page();

        var hash = PasswordHasher.Hash(Password);
        var phone = string.IsNullOrWhiteSpace(Phone) ? (object)DBNull.Value : Phone.Trim();

        if (AccountType == "Provider")
        {
            const string sql = @"
SET XACT_ABORT ON;
BEGIN TRANSACTION;
INSERT INTO User_Account (username, email, password_hash, account_status, phone)
VALUES (@username, @email, @hash, 'Pending', @phone);
INSERT INTO Food_Provider (user_id, business_name, business_type, license_number, description)
VALUES (SCOPE_IDENTITY(), @name, @type, @number, @extra);
COMMIT;";

            _db.Execute(sql,
                new SqlParameter("@username", Username.Trim()),
                new SqlParameter("@email", Email.Trim()),
                new SqlParameter("@hash", hash),
                new SqlParameter("@phone", phone),
                new SqlParameter("@name", BusinessName!.Trim()),
                new SqlParameter("@type", BusinessType),
                new SqlParameter("@number", LicenseNumber!.Trim()),
                new SqlParameter("@extra", Optional(Description)));
        }
        else
        {
            const string sql = @"
SET XACT_ABORT ON;
BEGIN TRANSACTION;
INSERT INTO User_Account (username, email, password_hash, account_status, phone)
VALUES (@username, @email, @hash, 'Pending', @phone);
INSERT INTO Recipient_Organization (user_id, organization_name, registration_number, organization_type, contact_person, capacity_description)
VALUES (SCOPE_IDENTITY(), @name, @number, @type, @contact, @extra);
COMMIT;";

            _db.Execute(sql,
                new SqlParameter("@username", Username.Trim()),
                new SqlParameter("@email", Email.Trim()),
                new SqlParameter("@hash", hash),
                new SqlParameter("@phone", phone),
                new SqlParameter("@name", OrganizationName!.Trim()),
                new SqlParameter("@number", RegistrationNumber!.Trim()),
                new SqlParameter("@type", OrganizationType),
                new SqlParameter("@contact", ContactPerson!.Trim()),
                new SqlParameter("@extra", Optional(CapacityDescription)));
        }

        TempData["Success"] = "Account created. You can sign in once an administrator approves it.";
        return RedirectToPage("/Account/Login");
    }

    private void ValidateTypeFields()
    {
        if (AccountType == "Provider")
        {
            RequireText(nameof(BusinessName), BusinessName, "Enter the business name.");
            RequireText(nameof(LicenseNumber), LicenseNumber, "Enter the license number.");
            if (BusinessType is null || !ProviderTypes.Contains(BusinessType))
                ModelState.AddModelError(nameof(BusinessType), "Choose the business type.");
        }
        else if (AccountType == "Recipient")
        {
            RequireText(nameof(OrganizationName), OrganizationName, "Enter the organization name.");
            RequireText(nameof(RegistrationNumber), RegistrationNumber, "Enter the registration number.");
            RequireText(nameof(ContactPerson), ContactPerson, "Enter the contact person.");
            if (OrganizationType is null || !RecipientTypes.Contains(OrganizationType))
                ModelState.AddModelError(nameof(OrganizationType), "Choose the organization type.");
        }
        else
        {
            ModelState.AddModelError(nameof(AccountType), "Choose an account type.");
        }
    }

    private void ValidateUniqueness()
    {
        if (!ModelState.IsValid)
            return;

        if (_db.Scalar<int>("SELECT COUNT(*) FROM User_Account WHERE username = @v", new SqlParameter("@v", Username.Trim())) > 0)
            ModelState.AddModelError(nameof(Username), "This username is already taken.");

        if (_db.Scalar<int>("SELECT COUNT(*) FROM User_Account WHERE email = @v", new SqlParameter("@v", Email.Trim())) > 0)
            ModelState.AddModelError(nameof(Email), "This email is already registered.");

        if (AccountType == "Provider" && !string.IsNullOrWhiteSpace(LicenseNumber)
            && _db.Scalar<int>("SELECT COUNT(*) FROM Food_Provider WHERE license_number = @v", new SqlParameter("@v", LicenseNumber.Trim())) > 0)
            ModelState.AddModelError(nameof(LicenseNumber), "This license number is already registered.");

        if (AccountType == "Recipient" && !string.IsNullOrWhiteSpace(RegistrationNumber)
            && _db.Scalar<int>("SELECT COUNT(*) FROM Recipient_Organization WHERE registration_number = @v", new SqlParameter("@v", RegistrationNumber.Trim())) > 0)
            ModelState.AddModelError(nameof(RegistrationNumber), "This registration number is already registered.");
    }

    private void RequireText(string field, string? value, string message)
    {
        if (string.IsNullOrWhiteSpace(value))
            ModelState.AddModelError(field, message);
    }

    private static object Optional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? DBNull.Value : value.Trim();
    }
}