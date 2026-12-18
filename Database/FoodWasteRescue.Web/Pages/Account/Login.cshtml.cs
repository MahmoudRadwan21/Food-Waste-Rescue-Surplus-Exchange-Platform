using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Account;

public class LoginModel : PageModel
{
    private readonly Database _db;
    private readonly OtpService _otp;

    public LoginModel(Database db, OtpService otp)
    {
        _db = db;
        _otp = otp;
    }

    [BindProperty]
    [Required(ErrorMessage = "Enter your username or email.")]
    public string Identifier { get; set; } = "";

    [BindProperty]
    [Required(ErrorMessage = "Enter your password.")]
    public string Password { get; set; } = "";

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    public IActionResult OnGet()
    {
        if (User.Identity?.IsAuthenticated == true)
            return LocalRedirect("/");

        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid)
            return Page();

        const string sql = @"
SELECT u.user_id, u.username, u.password_hash, u.account_status,
       CASE WHEN a.user_id IS NOT NULL THEN 'Administrator'
            WHEN p.user_id IS NOT NULL THEN 'Provider'
            WHEN r.user_id IS NOT NULL THEN 'Recipient'
       END AS role
FROM User_Account u
LEFT JOIN Administrator a ON a.user_id = u.user_id
LEFT JOIN Food_Provider p ON p.user_id = u.user_id
LEFT JOIN Recipient_Organization r ON r.user_id = u.user_id
WHERE u.username = @id OR u.email = @id";

        var user = _db.Query(
            sql,
            r => new LoginRow(
                r.GetInt32(0),
                r.GetString(1),
                r.GetString(2),
                r.GetString(3),
                r.IsDBNull(4) ? null : r.GetString(4)),
            new SqlParameter("@id", Identifier.Trim())).FirstOrDefault();

        if (user is null || !PasswordHasher.Verify(Password, user.PasswordHash))
        {
            ModelState.AddModelError(string.Empty, "Wrong username or password.");
            return Page();
        }

        if (user.Status != "Active")
        {
            var message = user.Status switch
            {
                "Pending" => "Your account is waiting for administrator approval.",
                "Suspended" => "Your account is suspended. Contact the administrator.",
                _ => "Your registration was rejected."
            };
            ModelState.AddModelError(string.Empty, message);
            return Page();
        }

        if (user.Role is null)
        {
            ModelState.AddModelError(string.Empty, "This account has no role assigned.");
            return Page();
        }

        if (user.Role == "Administrator")
        {
            _otp.Issue(user.UserId);
            TempData["2fa_user"] = user.UserId;
            TempData["2fa_tries"] = 0;
            if (!string.IsNullOrEmpty(ReturnUrl) && Url.IsLocalUrl(ReturnUrl))
                TempData["2fa_return"] = ReturnUrl;
            return RedirectToPage("Verify");
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.UserId.ToString()),
            new(ClaimTypes.Name, user.Username),
            new(ClaimTypes.Role, user.Role)
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity));

        if (!string.IsNullOrEmpty(ReturnUrl) && Url.IsLocalUrl(ReturnUrl))
            return LocalRedirect(ReturnUrl);

        return LocalRedirect(user.Role switch
        {
            "Provider" => "/Provider",
            _ => "/Recipient"
        });
    }

    private record LoginRow(int UserId, string Username, string PasswordHash, string Status, string? Role);
}