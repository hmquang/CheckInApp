using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using CheckIn.Application;
using CheckIn.Domain;
using CheckIn.Infrastructure;
using CheckIn.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

var builder = WebApplication.CreateBuilder(args);
var dataDir = builder.Configuration["DataDir"] ?? Path.Combine(builder.Environment.ContentRootPath, "App_Data");

builder.Services.AddInfrastructure(builder.Configuration, dataDir);
builder.Services.AddSingleton(new CheckInOptions(builder.Configuration.GetValue("CheckIn:OpenMinutesBefore", 120)));
builder.Services.AddSingleton<OrderService>().AddSingleton<AccountService>();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
{
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;   // chống CSRF
    o.ExpireTimeSpan = TimeSpan.FromDays(14);
    o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
    // Khóa tài xế là có hiệu lực ngay, không đợi cookie hết hạn
    o.Events.OnValidatePrincipal = async c =>
    {
        var users = c.HttpContext.RequestServices.GetRequiredService<IUserRepository>();
        if (await users.GetAsync(c.Principal!.ToActor().Id) is not { Active: true }) c.RejectPrincipal();
    };
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();

// Tạo tài khoản quản lý cho lần chạy đầu tiên
var accounts = app.Services.GetRequiredService<AccountService>();
if (!(await accounts.ListAsync()).Any(u => u.Role == Role.Admin))
{
    var phone = app.Configuration["Admin:Phone"] ?? "admin";
    var password = app.Configuration["Admin:Password"]
        ?? Convert.ToHexString(RandomNumberGenerator.GetBytes(5)).ToLowerInvariant();
    await accounts.CreateAsync("Quản lý", phone, password, Role.Admin);
    Console.WriteLine($"\n>>> Tài khoản quản lý: {phone}  |  Mật khẩu: {password}  (chỉ hiện 1 lần)\n");
}

// Đổi lỗi nghiệp vụ thành mã HTTP
app.Use(async (ctx, next) =>
{
    try { await next(); }
    catch (Exception e) when (e is DomainException or NotFoundException or ConflictException)
    {
        ctx.Response.StatusCode = e switch { NotFoundException => 404, ConflictException => 409, _ => 400 };
        await ctx.Response.WriteAsJsonAsync(new { error = e.Message });
    }
});

app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapApi();
app.Run();
