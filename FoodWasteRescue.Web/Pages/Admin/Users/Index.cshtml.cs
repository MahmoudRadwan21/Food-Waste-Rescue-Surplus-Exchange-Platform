using System.Data;
using System.Security.Claims;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Admin.Users;

[Authorize(Policy = "AdminOnly")]
public class IndexModel : PageModel
{
    private readonly Database _db;
    public static readonly string[] AllowedStatuses = { "Active", "Pending", "Suspended", "Rejected" };

    public IndexModel(Database db) => _db = db;

    [BindProperty(SupportsGet = true)]
    public string? Filter { get; set; }

    [BindProperty(SupportsGet = true, Name = "q")]
    public string? Q { get; set; }

    public string Query => AdminUi.CleanQuery(Q);
    public string ActiveFilter => AllowedStatuses.Contains(Filter) ? Filter! : "All";
    public List<UserRow> Users { get; private set; } = new();
    public Dictionary<string, int> Counts { get; private set; } = new(StringComparer.OrdinalIgnoreCase);
    public int TotalCount { get; private set; }

    public void OnGet() => LoadUsers(Query);

    public IActionResult OnGetSuggest(string? q)
    {
        var term = AdminUi.CleanQuery(q);
        if (term.Length == 0) return new JsonResult(Array.Empty<string>());
        var like = new SqlParameter("@q", SqlDbType.NVarChar, 120) { Value = AdminUi.EscapeLike(term) + "%" };
        const string sql = @"
SELECT TOP 8 s FROM (
    SELECT COALESCE(a.full_name, p.business_name, o.organization_name, u.username) AS s
    FROM User_Account u
    LEFT JOIN Administrator a ON a.user_id = u.user_id
    LEFT JOIN Food_Provider p ON p.user_id = u.user_id
    LEFT JOIN Recipient_Organization o ON o.user_id = u.user_id
    WHERE COALESCE(a.full_name, p.business_name, o.organization_name, u.username) LIKE @q ESCAPE '\'
    UNION
    SELECT u.username FROM User_Account u WHERE u.username LIKE @q ESCAPE '\'
    UNION
    SELECT u.email FROM User_Account u WHERE u.email LIKE @q ESCAPE '\'
) x ORDER BY s";
        return new JsonResult(_db.Query(sql, r => r.GetString(0), like));
    }

    public IActionResult OnPostSuspend(int userId) => ChangeStatus(userId, "Suspended", "Active");
    public IActionResult OnPostActivate(int userId) => ChangeStatus(userId, "Active", "Suspended");

    private IActionResult ChangeStatus(int userId, string newStatus, string currentStatus)
    {
        var route = new
        {
            q = string.IsNullOrEmpty(Query) ? null : Query,
            filter = ActiveFilter == "All" ? null : ActiveFilter
        };

        var adminId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        if (userId == adminId)
        {
            TempData["Error"] = "You cannot change your own account status.";
            return RedirectToPage(route);
        }

        var rows = _db.Execute(@"
UPDATE User_Account
SET account_status = @newStatus
WHERE user_id = @id
  AND account_status = @currentStatus
  AND (
      EXISTS (SELECT 1 FROM Food_Provider WHERE user_id = @id)
      OR EXISTS (SELECT 1 FROM Recipient_Organization WHERE user_id = @id)
  )",
            new SqlParameter("@newStatus", newStatus),
            new SqlParameter("@id", userId),
            new SqlParameter("@currentStatus", currentStatus));

        if (rows > 0)
        {
            var name = _db.Query(@"
SELECT COALESCE(p.business_name, o.organization_name, u.username)
FROM User_Account u
LEFT JOIN Food_Provider p ON p.user_id = u.user_id
LEFT JOIN Recipient_Organization o ON o.user_id = u.user_id
WHERE u.user_id = @id",
                r => r.GetString(0),
                new SqlParameter("@id", userId)).First();

            TempData["Success"] = $"{name} is now {newStatus.ToLower()}.";
        }
        else
        {
            TempData["Error"] = "User was not found or its status cannot be changed.";
        }

        return RedirectToPage(route);
    }

    private void LoadUsers(string query)
    {
        var hasQ = query.Length > 0;
        var sql = @"
SELECT
    u.user_id,
    u.username,
    u.email,
    u.phone,
    u.account_status,
    u.created_at,
    CASE
        WHEN a.user_id IS NOT NULL THEN 'Administrator'
        WHEN p.user_id IS NOT NULL THEN 'Food Provider'
        WHEN o.user_id IS NOT NULL THEN 'Recipient Organization'
        ELSE 'Unknown'
    END AS role_name,
    COALESCE(a.full_name, p.business_name, o.organization_name, u.username) AS display_name
FROM User_Account u
LEFT JOIN Administrator a ON a.user_id = u.user_id
LEFT JOIN Food_Provider p ON p.user_id = u.user_id
LEFT JOIN Recipient_Organization o ON o.user_id = u.user_id
WHERE (@hasQ = 0
   OR COALESCE(a.full_name, p.business_name, o.organization_name, u.username) LIKE @like ESCAPE '\'
   OR u.username LIKE @like ESCAPE '\'
   OR u.email LIKE @like ESCAPE '\')
ORDER BY u.created_at DESC";

        var like = new SqlParameter("@like", SqlDbType.NVarChar, 120) { Value = "%" + AdminUi.EscapeLike(query) + "%" };
        var all = _db.Query(sql,
            r => new UserRow(r.GetInt32(0), r.GetString(1), r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3),
                r.GetString(4), r.GetDateTime(5), r.GetString(6), r.GetString(7)),
            new SqlParameter("@hasQ", hasQ ? 1 : 0), like);

        TotalCount = all.Count;
        foreach (var s in AllowedStatuses)
            Counts[s] = all.Count(x => x.Status == s);

        Users = ActiveFilter == "All"
            ? all
            : all.Where(x => x.Status == ActiveFilter).ToList();
    }

    public record UserRow(int Id, string Username, string Email, string? Phone, string Status, DateTime CreatedAt, string Role, string DisplayName);
}
