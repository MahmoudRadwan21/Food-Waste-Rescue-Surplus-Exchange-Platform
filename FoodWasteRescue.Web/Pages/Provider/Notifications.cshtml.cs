using System.Security.Claims;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace FoodWasteRescue.Web.Pages.Provider;

public class NotificationsModel : PageModel
{
    private readonly Database _db;
    public NotificationsModel(Database db) => _db = db;
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public List<NotificationRow> Notifications { get; private set; } = new();
    public DateTime ServerNow { get; private set; }
    public int UnreadCount => Notifications.Count(n => !n.IsRead);

    public void OnGet()
    {
        ServerNow = _db.Scalar<DateTime>("SELECT SYSDATETIME()");
        Notifications = _db.Query(@"SELECT notification_id, notification_type, message, created_at, is_read
            FROM User_Notification
            WHERE user_id = @me
            ORDER BY created_at DESC, notification_id DESC",
            r => new NotificationRow(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetDateTime(3), r.GetBoolean(4)),
            new SqlParameter("@me", UserId));
    }

    public IActionResult OnPostMarkRead(int notificationId)
    {
        _db.Execute(@"UPDATE User_Notification SET is_read = 1 WHERE notification_id = @id AND user_id = @me",
            new SqlParameter("@id", notificationId), new SqlParameter("@me", UserId));
        return RedirectToPage();
    }

    public IActionResult OnPostMarkUnread(int notificationId)
    {
        _db.Execute(@"UPDATE User_Notification SET is_read = 0 WHERE notification_id = @id AND user_id = @me",
            new SqlParameter("@id", notificationId), new SqlParameter("@me", UserId));
        return RedirectToPage();
    }

    public IActionResult OnPostMarkAllRead()
    {
        _db.Execute("UPDATE User_Notification SET is_read = 1 WHERE user_id = @me AND ISNULL(is_read, 0) = 0",
            new SqlParameter("@me", UserId));
        return RedirectToPage();
    }

    public IActionResult OnPostDelete(int notificationId)
    {
        _db.Execute("DELETE FROM User_Notification WHERE notification_id = @id AND user_id = @me",
            new SqlParameter("@id", notificationId), new SqlParameter("@me", UserId));
        return RedirectToPage();
    }

    public record NotificationRow(int Id, string Type, string Message, DateTime Date, bool IsRead);
}