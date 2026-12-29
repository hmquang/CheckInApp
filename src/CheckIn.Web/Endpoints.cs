using System.Security.Claims;
using CheckIn.Application;
using CheckIn.Domain;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;

namespace CheckIn.Web;

public sealed record LoginRequest(string Phone, string Password);
public sealed record NewDriverRequest(string Name, string Phone, string Password);
public sealed record ActiveRequest(bool Active);
public sealed record PasswordRequest(string Password);
public sealed record AssignRequest(Guid DriverId);
public sealed record ReasonRequest(string? Reason);

public static class Endpoints
{
    public static Actor ToActor(this ClaimsPrincipal p) =>
        new(Guid.Parse(p.FindFirstValue(ClaimTypes.NameIdentifier)!), p.FindFirstValue(ClaimTypes.Name)!);

    public static void MapApi(this WebApplication app)
    {
        var api = app.MapGroup("/api");

        api.MapPost("/login", async (LoginRequest r, AccountService accounts, HttpContext ctx) =>
        {
            var user = await accounts.LoginAsync(r.Phone ?? "", r.Password ?? "");
            if (user is null) return Results.Json(new { error = "Sai số điện thoại hoặc mật khẩu." }, statusCode: 401);
            var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ClaimTypes.Name, user.Name),
                new Claim(ClaimTypes.Role, user.Role.ToString())
            ], CookieAuthenticationDefaults.AuthenticationScheme);
            await ctx.SignInAsync(new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = true });
            return Results.Ok(new { user.Name, user.Role });
        }).RequireRateLimiting("login");

        api.MapPost("/logout", async (HttpContext ctx) => { await ctx.SignOutAsync(); return Results.NoContent(); });

        api.MapGet("/me", (ClaimsPrincipal p) =>
            Results.Ok(new { name = p.ToActor().Name, role = p.FindFirstValue(ClaimTypes.Role) }))
            .RequireAuthorization();

        MapAdmin(api.MapGroup("/admin").RequireAuthorization(p => p.RequireRole(nameof(Role.Admin))));
        MapDriver(api.MapGroup("/driver").RequireAuthorization(p => p.RequireRole(nameof(Role.Driver))));

        // Ảnh: chỉ quản lý hoặc tài xế của đơn đó được xem
        api.MapGet("/orders/{id:guid}/photos/{kind}", async (Guid id, string kind, OrderService orders,
            IPhotoStorage photos, ClaimsPrincipal p) =>
        {
            var s = (await orders.GetAsync(id)).ToState();
            if (!p.IsInRole(nameof(Role.Admin)) && s.DriverId != p.ToActor().Id) return Results.NotFound();
            var name = kind == "checkin" ? s.CheckInPhoto : kind == "booking" ? s.BookingPhoto : null;
            return name is not null && photos.Open(name) is { } f
                ? Results.Stream(f.Content, f.ContentType)
                : Results.NotFound();
        }).RequireAuthorization();
    }

    private static void MapAdmin(RouteGroupBuilder g)
    {
        g.MapGet("/drivers", async (AccountService a) => (await a.ListAsync())
            .Where(u => u.Role == Role.Driver).OrderBy(u => u.Name)
            .Select(u => new { u.Id, u.Name, u.Phone, u.Active }));
        g.MapPost("/drivers", async (NewDriverRequest r, AccountService a) =>
        {
            var u = await a.CreateAsync(r.Name, r.Phone, r.Password, Role.Driver);
            return Results.Ok(new { u.Id });
        });
        g.MapPut("/drivers/{id:guid}/active", (Guid id, ActiveRequest r, AccountService a) => a.SetActiveAsync(id, r.Active));
        g.MapPut("/drivers/{id:guid}/password", (Guid id, PasswordRequest r, AccountService a) => a.ResetPasswordAsync(id, r.Password));

        g.MapGet("/orders", async (DateTimeOffset from, DateTimeOffset to, OrderService s) =>
            (await s.ListAsync(from, to, null)).Select(o => o.ToState()));
        g.MapPost("/orders", async (OrderDetails d, OrderService s, ClaimsPrincipal p) =>
            (await s.CreateAsync(d, p.ToActor())).ToState());
        g.MapPut("/orders/{id:guid}", async (Guid id, OrderDetails d, OrderService s, ClaimsPrincipal p) =>
            (await s.EditAsync(id, d, p.ToActor())).ToState());
        g.MapPost("/orders/{id:guid}/assign", async (Guid id, AssignRequest r, OrderService s, ClaimsPrincipal p) =>
            (await s.AssignAsync(id, r.DriverId, p.ToActor())).ToState());
        g.MapPost("/orders/{id:guid}/cancel", async (Guid id, ReasonRequest r, OrderService s, ClaimsPrincipal p) =>
            (await s.CancelAsync(id, r.Reason ?? "", p.ToActor())).ToState());
    }

    private static void MapDriver(RouteGroupBuilder g)
    {
        // Đơn của tôi: từ 2 ngày trước tới 30 ngày sau, bỏ đơn đã hủy
        g.MapGet("/orders", async (OrderService s, IClock clock, CheckInOptions opt, ClaimsPrincipal p) =>
            (await s.ListAsync(clock.Now.AddDays(-2), clock.Now.AddDays(30), p.ToActor().Id))
                .Where(o => o.Status != OrderStatus.Cancelled)
                .Select(o => new { order = o.ToState(), checkInOpensAt = o.Details.PickupAt - opt.OpenBefore }));

        g.MapPost("/orders/{id:guid}/accept", async (Guid id, OrderService s, ClaimsPrincipal p) =>
            (await s.AcceptAsync(id, p.ToActor())).ToState());
        g.MapPost("/orders/{id:guid}/reject", async (Guid id, ReasonRequest r, OrderService s, ClaimsPrincipal p) =>
            (await s.RejectAsync(id, r.Reason ?? "", p.ToActor())).ToState());

        g.MapPost("/orders/{id:guid}/checkin", (Guid id, IFormFile photo, [FromForm] double? lat, [FromForm] double? lng,
            OrderService s, ClaimsPrincipal p) =>
            Upload(photo, async stream => await s.CheckInAsync(id, stream, Point(lat, lng), p.ToActor())))
            .DisableAntiforgery();   // đã chặn CSRF bằng cookie SameSite=Strict
        g.MapPost("/orders/{id:guid}/complete", (Guid id, IFormFile photo, [FromForm] double? lat, [FromForm] double? lng,
            OrderService s, ClaimsPrincipal p) =>
            Upload(photo, async stream => await s.CompleteAsync(id, stream, Point(lat, lng), p.ToActor())))
            .DisableAntiforgery();
    }

    private static GeoPoint? Point(double? lat, double? lng) =>
        lat is >= -90 and <= 90 && lng is >= -180 and <= 180 ? new GeoPoint(lat.Value, lng.Value) : null;

    private static async Task<OrderState> Upload(IFormFile photo, Func<Stream, Task<Order>> action)
    {
        await using var stream = photo.OpenReadStream();
        return (await action(stream)).ToState();
    }
}
