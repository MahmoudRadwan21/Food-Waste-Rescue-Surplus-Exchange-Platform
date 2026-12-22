using Microsoft.Data.SqlClient;
using System.Security.Claims;
using FoodWasteRescue.Web.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorPages(options =>
{
    options.Conventions.AuthorizeFolder("/Admin", "AdminOnly");
    options.Conventions.AuthorizeFolder("/Provider", "ProviderOnly");
    options.Conventions.AuthorizeFolder("/Recipient", "RecipientOnly");
});

builder.Services.AddSingleton<Database>();
builder.Services.AddSingleton<OtpService>();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy("AdminOnly", policy => policy.RequireRole("Administrator"))
    .AddPolicy("ProviderOnly", policy => policy.RequireRole("Provider"))
    .AddPolicy("RecipientOnly", policy => policy.RequireRole("Recipient"));

var app = builder.Build();

var seedDb = app.Services.GetRequiredService<Database>();
AdminSeeder.Seed(seedDb, app.Configuration);
if (app.Environment.IsDevelopment())
    AdminSeeder.SeedDemoAccounts(seedDb, app.Configuration);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");

    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/StatusCode", "?code={0}");

app.UseHttpsRedirection();

app.UseRouting();

app.UseAuthentication();

app.UseAuthorization();

app.MapPost("/Account/Logout", async (HttpContext context) =>
{
    await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect("/");
});

app.MapGet("/Account/Logout", () => Results.Redirect("/"));

var notifApi = app.MapGroup("/api/notifications").RequireAuthorization();

notifApi.MapGet("", (HttpContext ctx, Database db, int? take) =>
{
    var uidStr = ctx.User.FindFirstValue(ClaimTypes.NameIdentifier);
    if (!int.TryParse(uidStr, out var uid)) return Results.Unauthorized();
    var limit = Math.Clamp(take ?? 50, 1, 100);

    var stats = db.Query(
        @"SELECT
            (SELECT COUNT(*) FROM User_Notification WHERE user_id = @me AND ISNULL(is_read, 0) = 0),
            (SELECT COUNT(*) FROM User_Notification WHERE user_id = @me),
            SYSDATETIME()",
        r => (Unread: r.GetInt32(0), Total: r.GetInt32(1), Now: r.GetDateTime(2)),
        new SqlParameter("@me", uid)).First();

    var items = db.Query(
        @"SELECT TOP (@take) notification_id, notification_type, message, created_at, is_read
          FROM User_Notification
          WHERE user_id = @me
          ORDER BY created_at DESC, notification_id DESC",
        r => new
        {
            id = r.GetInt32(0),
            type = r.GetString(1),
            message = r.GetString(2),
            createdAt = r.GetDateTime(3),
            isRead = r.GetBoolean(4)
        },
        new SqlParameter("@take", limit),
        new SqlParameter("@me", uid));

    return Results.Ok(new { unreadCount = stats.Unread, totalCount = stats.Total, serverNow = stats.Now, items });
});

notifApi.MapPost("/{id:int}/read", (int id, HttpContext ctx, Database db) =>
{
    var uidStr = ctx.User.FindFirstValue(ClaimTypes.NameIdentifier);
    if (!int.TryParse(uidStr, out var uid)) return Results.Unauthorized();

    db.Execute(
        "UPDATE User_Notification SET is_read = 1 WHERE notification_id = @id AND user_id = @me",
        new SqlParameter("@id", id),
        new SqlParameter("@me", uid));

    var unread = db.Scalar<int>(
        "SELECT COUNT(*) FROM User_Notification WHERE user_id = @me AND ISNULL(is_read, 0) = 0",
        new SqlParameter("@me", uid));

    return Results.Ok(new { unreadCount = unread });
});

notifApi.MapPost("/{id:int}/unread", (int id, HttpContext ctx, Database db) =>
{
    var uidStr = ctx.User.FindFirstValue(ClaimTypes.NameIdentifier);
    if (!int.TryParse(uidStr, out var uid)) return Results.Unauthorized();

    db.Execute(
        "UPDATE User_Notification SET is_read = 0 WHERE notification_id = @id AND user_id = @me",
        new SqlParameter("@id", id),
        new SqlParameter("@me", uid));

    var unread = db.Scalar<int>(
        "SELECT COUNT(*) FROM User_Notification WHERE user_id = @me AND ISNULL(is_read, 0) = 0",
        new SqlParameter("@me", uid));

    return Results.Ok(new { unreadCount = unread });
});

notifApi.MapPost("/read-all", (HttpContext ctx, Database db) =>
{
    var uidStr = ctx.User.FindFirstValue(ClaimTypes.NameIdentifier);
    if (!int.TryParse(uidStr, out var uid)) return Results.Unauthorized();

    db.Execute(
        "UPDATE User_Notification SET is_read = 1 WHERE user_id = @me AND ISNULL(is_read, 0) = 0",
        new SqlParameter("@me", uid));

    return Results.Ok(new { unreadCount = 0 });
});

notifApi.MapDelete("/{id:int}", (int id, HttpContext ctx, Database db) =>
{
    var uidStr = ctx.User.FindFirstValue(ClaimTypes.NameIdentifier);
    if (!int.TryParse(uidStr, out var uid)) return Results.Unauthorized();

    db.Execute(
        "DELETE FROM User_Notification WHERE notification_id = @id AND user_id = @me",
        new SqlParameter("@id", id),
        new SqlParameter("@me", uid));

    var unread = db.Scalar<int>(
        "SELECT COUNT(*) FROM User_Notification WHERE user_id = @me AND ISNULL(is_read, 0) = 0",
        new SqlParameter("@me", uid));

    return Results.Ok(new { unreadCount = unread });
});

notifApi.MapPost("/bulk", (BulkNotificationRequest payload, HttpContext ctx, Database db) =>
{
    var uidStr = ctx.User.FindFirstValue(ClaimTypes.NameIdentifier);
    if (!int.TryParse(uidStr, out var uid)) return Results.Unauthorized();

    var ids = (payload.Ids ?? Array.Empty<int>()).Distinct().Take(100).ToArray();
    if (ids.Length == 0)
    {
        var cur = db.Scalar<int>("SELECT COUNT(*) FROM User_Notification WHERE user_id = @me AND ISNULL(is_read, 0) = 0", new SqlParameter("@me", uid));
        return Results.Ok(new { unreadCount = cur });
    }

    var placeholders = string.Join(",", ids.Select((_, i) => $"@p{i}"));
    var sqlParams = new List<SqlParameter> { new SqlParameter("@me", uid) };
    for (int i = 0; i < ids.Length; i++) sqlParams.Add(new SqlParameter($"@p{i}", ids[i]));

    var action = (payload.Action ?? "").Trim().ToLowerInvariant();
    string? sql = action switch
    {
        "read" => $"UPDATE User_Notification SET is_read = 1 WHERE user_id = @me AND notification_id IN ({placeholders})",
        "unread" => $"UPDATE User_Notification SET is_read = 0 WHERE user_id = @me AND notification_id IN ({placeholders})",
        "delete" => $"DELETE FROM User_Notification WHERE user_id = @me AND notification_id IN ({placeholders})",
        _ => null
    };

    if (sql is null) return Results.BadRequest(new { error = "Invalid bulk action." });
    db.Execute(sql, sqlParams.ToArray());

    var unread = db.Scalar<int>(
        "SELECT COUNT(*) FROM User_Notification WHERE user_id = @me AND ISNULL(is_read, 0) = 0",
        new SqlParameter("@me", uid));

    return Results.Ok(new { unreadCount = unread });
});
app.MapStaticAssets();

app.MapRazorPages()
   .WithStaticAssets();

app.Run();