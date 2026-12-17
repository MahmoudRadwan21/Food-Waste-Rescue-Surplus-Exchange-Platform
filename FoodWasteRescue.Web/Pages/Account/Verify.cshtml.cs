using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Account;

public class VerifyModel : PageModel
{
    private const int MaxTries = 5;

    private readonly Database _db;
    private readonly OtpService _otp;

    public VerifyModel(Database db, OtpService otp)
    {
        _db = db;
        _otp = otp;
    }

    [BindProperty]
    [Required(ErrorMessage = "Enter the 6-digit code.")]
    [RegularExpression(@"^\d{6}$", ErrorMessage = "The code is exactly 6 digits.")]
    public string Code { get; set; } = "";

    public string? Notice { get; set; }

    private int? PendingUser()
    {
        var value = TempData.Peek("2fa_user");
        return value is null ? null : Convert.ToInt32(value);
    }

    private void ClearPending()
    {
        TempData.Remove("2fa_user");
        TempData.Remove("2fa_tries");
        TempData.Remove("2fa_return");
    }

    public IActionResult OnGet()
    {
        if (User.Identity?.IsAuthenticated == true)
            return LocalRedirect("/");

        if (PendingUser() is null)
            return RedirectToPage("Login");

        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var userId = PendingUser();
        if (userId is null)
            return RedirectToPage("Login");

        if (!ModelState.IsValid)
            return Page();

        var tries = Convert.ToInt32(TempData.Peek("2fa_tries") ?? 0) + 1;
        TempData["2fa_tries"] = tries;

        if (!_otp.Verify(userId.Value, Code))
        {
            if (tries >= MaxTries)
            {
                _otp.Clear(userId.Value);
                ClearPending();
                return RedirectToPage("Login");
            }

            ModelState.Remove(nameof(Code));
            Code = "";
            ModelState.AddModelError(string.Empty,
                $"Wrong or expired code. {MaxTries - tries} attempt(s) left.");
            return Page();
        }

        var username = _db.Scalar<string>(
            @"SELECT u.username
              FROM User_Account u
              JOIN Administrator a ON a.user_id = u.user_id
              WHERE u.user_id = @id AND u.account_status = 'Active'",
            new SqlParameter("@id", userId.Value));

        if (username is null)
        {
            ClearPending();
            return RedirectToPage("Login");
        }

        var returnUrl = TempData.Peek("2fa_return") as string;
        ClearPending();

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.Value.ToString()),
            new(ClaimTypes.Name, username),
            new(ClaimTypes.Role, "Administrator")
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity));

        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
            return LocalRedirect(returnUrl);

        return LocalRedirect("/Admin");
    }

    public IActionResult OnPostResend()
    {
        var userId = PendingUser();
        if (userId is null)
            return RedirectToPage("Login");

        _otp.Issue(userId.Value);
        TempData["2fa_tries"] = 0;

        ModelState.Clear();
        Code = "";
        Notice = "A new code was issued. The previous code no longer works.";
        return Page();
    }

    public IActionResult OnPostCancel()
    {
        var userId = PendingUser();
        if (userId is not null)
            _otp.Clear(userId.Value);

        ClearPending();
        return RedirectToPage("Login");
    }
}