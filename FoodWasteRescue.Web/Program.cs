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
AdminSeeder.Seed(seedDb);
if (app.Environment.IsDevelopment())
    AdminSeeder.SeedDemoAccounts(seedDb);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");

    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseRouting();

app.Use(async (ctx, next) =>
{
    if (app.Environment.IsDevelopment() && ctx.Request.Query.TryGetValue("role", out var r))
        ctx.Response.Cookies.Append("dev_role", r.ToString());
    await next();
});

app.UseAuthentication();

app.UseAuthorization();

app.MapPost("/Account/Logout", async (HttpContext context) =>
{
    await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect("/");
});

app.MapGet("/Account/Logout", () => Results.Redirect("/"));

app.MapStaticAssets();

app.MapRazorPages()
   .WithStaticAssets();

app.Run();