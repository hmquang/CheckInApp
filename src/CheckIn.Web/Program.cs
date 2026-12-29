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
builder.Services.AddSingleton<OrderService>().AddSingleton<AccountService>()
    .AddSingleton<CompanyService>().AddSingleton<RoleService>().AddSingleton<OrderStatusService>()
    .AddSingleton<OrderTypeService>();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// Mỗi quyền là một policy: vào được API khi cookie đăng nhập có claim "perm" tương ứng.
builder.Services.AddAuthorization(o =>
{
    foreach (var (code, _) in Permissions.Catalog)
        o.AddPolicy(code, p => p.RequireClaim(PermissionClaim.Type, code));
});

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
{
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;   // chống CSRF
    o.ExpireTimeSpan = TimeSpan.FromDays(14);
    o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
    // Đổi trạng thái hoặc quyền là có hiệu lực ngay, không đợi cookie hết hạn
    o.Events.OnValidatePrincipal = async c =>
    {
        var users = c.HttpContext.RequestServices.GetRequiredService<IUserRepository>();
        var roles = c.HttpContext.RequestServices.GetRequiredService<IRoleRepository>();
        var user = await users.GetAsync(c.Principal!.ToActor().Id);
        if (user is null || !user.Status.CanLogin()) { c.RejectPrincipal(); return; }

        var role = await roles.GetAsync(user.RoleId);
        var perms = (await roles.ListPermissionsAsync(user.RoleId)).Select(p => p.Code)
            .OrderBy(x => x, StringComparer.Ordinal).ToList();
        var current = c.Principal!.FindAll(PermissionClaim.Type).Select(x => x.Value)
            .OrderBy(x => x, StringComparer.Ordinal).ToList();
        if (perms.SequenceEqual(current) && c.Principal.FindFirstValue(ClaimTypes.Role) == role?.Code) return;

        // Quyền vừa đổi: làm mới cookie ngay
        var claims = c.Principal.Claims
            .Where(x => x.Type != PermissionClaim.Type && x.Type != ClaimTypes.Role)
            .Append(new Claim(ClaimTypes.Role, role?.Code ?? ""))
            .Concat(perms.Select(p => new Claim(PermissionClaim.Type, p)))
            .ToList();
        c.ReplacePrincipal(new ClaimsPrincipal(
            new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)));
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

// Danh mục quyền và hai vai trò hệ thống: Quản lý, Nhân viên
var roleService = app.Services.GetRequiredService<RoleService>();
await roleService.SeedAsync();

// Danh mục trạng thái đơn
await app.Services.GetRequiredService<OrderStatusService>().SeedAsync();

// Danh mục loại đơn
await app.Services.GetRequiredService<OrderTypeService>().SeedAsync();

// Tạo tài khoản quản lý cho lần chạy đầu tiên
var accounts = app.Services.GetRequiredService<AccountService>();
var company = await app.Services.GetRequiredService<CompanyService>().EnsureDefaultAsync();
if (!(await accounts.ListAsync()).Any(u => u.RoleId == SystemRoles.AdminId))
{
    var phone = app.Configuration["Admin:Phone"] ?? "admin";
    var password = app.Configuration["Admin:Password"]
        ?? Convert.ToHexString(RandomNumberGenerator.GetBytes(5)).ToLowerInvariant();
    await accounts.CreateAsync("Quản lý", phone, password, SystemRoles.AdminId, company.Id);
    Console.WriteLine($"\n>>> Tài khoản quản lý: {phone}  |  Mật khẩu: {password}  (chỉ hiện 1 lần)");
    Console.WriteLine($">>> Công ty: {company.Name} ({company.Code})\n");
}

// Đổi lỗi nghiệp vụ thành mã HTTP
app.Use(async (ctx, next) =>
{
    try { await next(); }
    catch (Exception e) when (e is DomainException or NotFoundException or ConflictException)
    {
        ctx.Response.StatusCode = e switch { DomainException => 400, NotFoundException => 404, _ => 409 };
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
