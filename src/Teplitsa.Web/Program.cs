using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Teplitsa.Domain;
using Teplitsa.Infrastructure;
using Teplitsa.Web.Components;
using Teplitsa.Web.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents().AddInteractiveServerComponents();

// --- инфраструктура и доменные сервисы (внедрение зависимостей) ---
builder.Services.AddInfrastructure("Data Source=teplitsa.db");
builder.Services.AddSingleton<DeviceFactory>();
builder.Services.AddSingleton<ManualControlService>();
builder.Services.AddSingleton<GreenhouseSimulation>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<GreenhouseSimulation>());
builder.Services.AddSingleton<GreenhouseFacade>();

// --- аутентификация и авторизация по ролям ---
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.LoginPath = "/login";
        o.AccessDeniedPath = "/denied";
        o.ExpireTimeSpan = TimeSpan.FromHours(8);
        o.SlidingExpiration = true;
    });
builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<GreenhouseDbContext>();
    db.Database.Migrate();           // создаёт или обновляет схему при старте
    DbSeeder.Seed(db);
    DbSeeder.SeedUsers(db);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

if (!app.Environment.IsDevelopment()) app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapPost("/auth/login", async (HttpContext ctx, GreenhouseDbContext db, IAntiforgery antiforgery) =>
{
    await antiforgery.ValidateRequestAsync(ctx);
    var form = await ctx.Request.ReadFormAsync();
    var login = form["login"].ToString().Trim();
    var password = form["password"].ToString();
    var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Login == login);
    if (user is null || !PasswordHashing.Verify(password, user.PasswordHash))
        return Results.Redirect("/login?error=1");
    var claims = new[] {
        new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
        new Claim(ClaimTypes.Name, user.DisplayName),
        new Claim(ClaimTypes.Role, user.Role.ToString())
    };
    await ctx.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
        new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)));
    return Results.Redirect("/dashboard");
}).AllowAnonymous();

app.MapPost("/auth/logout", async (HttpContext ctx, IAntiforgery antiforgery) =>
{
    await antiforgery.ValidateRequestAsync(ctx);
    await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect("/login");
}).RequireAuthorization();

app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Run();
