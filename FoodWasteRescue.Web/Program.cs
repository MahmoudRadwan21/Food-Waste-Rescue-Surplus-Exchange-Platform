using FoodWasteRescue.Web.Data;
var builder = WebApplication.CreateBuilder(args);


builder.Services.AddRazorPages();
builder.Services.AddSingleton<Database>();

var app = builder.Build();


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


app.UseAuthorization();

app.MapStaticAssets();

app.MapRazorPages()
   .WithStaticAssets();

app.Run();
