using System.Security.Claims;
using CheckIn.Application;
using CheckIn.Domain;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;

namespace CheckIn.Web;

public sealed record LoginRequest(string Phone, string Password);
public sealed record NewDriverRequest(string Name, string Phone, string Password, Guid RoleId, Guid CompanyId);
public sealed record StatusRequest(AccountStatus Status);
public sealed record PasswordRequest(string Password);
public sealed record AssignRequest(Guid DriverId);
public sealed record ReasonRequest(string? Reason);
public sealed record CompanyRequest(string Code, string Name, string Mst, string Address);
public sealed record CompanyOfUserRequest(Guid CompanyId);
public sealed record RoleRequest(string Code, string Name, string Description);
public sealed record RolePermissionsRequest(IReadOnlyList<string> Codes);
public sealed record OrderStatusRequest(string Name, string Description);
public sealed record OrderTypeRequest(string Code, string Name, string Description);

public static class Endpoints
{
    public static Actor ToActor(this ClaimsPrincipal p) =>
        new(Guid.Parse(p.FindFirstValue(ClaimTypes.NameIdentifier)!), p.FindFirstValue(ClaimTypes.Name)!);

    public static void MapApi(this WebApplication app)
    {
        var api = app.MapGroup("/api");

        api.MapPost("/login", async (LoginRequest r, AccountService accounts, RoleService roles, HttpContext ctx) =>
        {
            var user = await accounts.LoginAsync(r.Phone ?? "", r.Password ?? "");
            if (user is null) return Results.Json(new { error = "Sai số điện thoại hoặc mật khẩu." }, statusCode: 401);
            var role = await roles.GetAsync(user.RoleId);
            var perms = await roles.GetPermissionsAsync(user.RoleId);
            var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ClaimTypes.Name, user.Name),
                new Claim(ClaimTypes.Role, role.Code),
                .. perms.Select(p => new Claim(PermissionClaim.Type, p.Code))
            ], CookieAuthenticationDefaults.AuthenticationScheme);
            await ctx.SignInAsync(new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = true });
            return Results.Ok(new
            {
                user.Name, user.RoleId, role = role.Code, roleName = role.Name,
                permissions = perms.Select(p => p.Code).ToArray()
            });
        }).RequireRateLimiting("login");

        api.MapPost("/logout", async (HttpContext ctx) => { await ctx.SignOutAsync(); return Results.NoContent(); });

        api.MapGet("/me", async (ClaimsPrincipal p, IUserRepository users, IRoleRepository roles, ICompanyRepository companies) =>
        {
            var actor = p.ToActor();
            var user = await users.GetAsync(actor.Id);
            var company = user is null ? null : await companies.GetAsync(user.CompanyId);
            var role = user is null ? null : await roles.GetAsync(user.RoleId);
            var perms = user is null ? new List<Permission>() : await roles.ListPermissionsAsync(user.RoleId);
            return Results.Ok(new
            {
                name = actor.Name,
                role = role?.Code,
                roleName = role?.Name,
                companyId = user?.CompanyId,
                companyName = company?.Name,
                permissions = perms.Select(p => p.Code).ToArray()
            });
        }).RequireAuthorization();

        // Danh mục trạng thái đơn: mọi tài khoản đã đăng nhập đều đọc được để hiện tên trạng thái
        api.MapGet("/order-statuses", async (OrderStatusService s) => await s.ListAsync()).RequireAuthorization();

        // Danh mục loại đơn
        api.MapGet("/order-types", async (OrderTypeService s) => await s.ListAsync()).RequireAuthorization();

        MapAdmin(api.MapGroup("/admin").RequireAuthorization(Permissions.PageAdmin));
        MapDriver(api.MapGroup("/driver").RequireAuthorization(Permissions.PageDriver));

        // Ảnh: chỉ quản lý hoặc tài xế của đơn đó được xem
        api.MapGet("/orders/{id:guid}/photos/{kind}", async (Guid id, string kind, OrderService orders,
            IPhotoStorage photos, ClaimsPrincipal p) =>
        {
            var s = (await orders.GetAsync(id)).ToState();
            if (!p.HasClaim(PermissionClaim.Type, Permissions.PageAdmin) && s.DriverId != p.ToActor().Id)
                return Results.NotFound();
            var name = kind == "checkin" ? s.CheckInPhoto : kind == "booking" ? s.BookingPhoto : null;
            return name is not null && photos.Open(name) is { } f
                ? Results.Stream(f.Content, f.ContentType)
                : Results.NotFound();
        }).RequireAuthorization();
    }

    private static void MapAdmin(RouteGroupBuilder g)
    {
        // Danh sách tài khoản nhân viên: mọi tài khoản không mang vai trò quản lý
        g.MapGet("/drivers", async (AccountService a, RoleService r, CompanyService c) =>
        {
            var roleList = await r.ListAsync();
            var rolePerms = new Dictionary<Guid, List<string>>();
            foreach (var role in roleList)
                rolePerms[role.Id] = (await r.GetPermissionsAsync(role.Id)).Select(p => p.Code).ToList();
            var managers = roleList.Where(x => rolePerms[x.Id].Contains(Permissions.PageAdmin)).Select(x => x.Id).ToHashSet();
            var roleNames = roleList.ToDictionary(x => x.Id, x => x.Name);
            var companies = (await c.ListAsync()).ToDictionary(x => x.Id, x => x.Name);
            return (await a.ListAsync())
                .Where(u => !managers.Contains(u.RoleId)).OrderBy(u => u.Name)
                .Select(u => new
                {
                    u.Id, u.Name, u.Phone, u.Status, u.CompanyId, u.RoleId,
                    RoleName = roleNames.GetValueOrDefault(u.RoleId, ""),
                    CompanyName = companies.GetValueOrDefault(u.CompanyId, ""),
                    CanTakeOrder = u.Status.CanTakeOrder()
                                  && rolePerms.GetValueOrDefault(u.RoleId, []).Contains(Permissions.OrderAccept)
                });
        }).RequireAuthorization(Permissions.StaffManage);

        g.MapPost("/drivers", async (NewDriverRequest r, AccountService a) =>
        {
            var u = await a.CreateAsync(r.Name, r.Phone, r.Password, r.RoleId, r.CompanyId);
            return Results.Ok(new { u.Id });
        }).RequireAuthorization(Permissions.StaffManage);

        g.MapPut("/drivers/{id:guid}/status", (Guid id, StatusRequest r, AccountService a) => a.SetStatusAsync(id, r.Status))
            .RequireAuthorization(Permissions.StaffManage);
        g.MapPut("/drivers/{id:guid}/password", (Guid id, PasswordRequest r, AccountService a) => a.ResetPasswordAsync(id, r.Password))
            .RequireAuthorization(Permissions.StaffManage);
        g.MapPut("/drivers/{id:guid}/company", (Guid id, CompanyOfUserRequest r, AccountService a) => a.SetCompanyAsync(id, r.CompanyId))
            .RequireAuthorization(Permissions.StaffManage);

        // Công ty: mọi tài khoản đều phải thuộc một công ty
        g.MapGet("/companies", async (CompanyService c) => (await c.ListAsync()).OrderBy(x => x.Name))
            .RequireAuthorization(Permissions.CompanyManage);
        g.MapPost("/companies", async (CompanyRequest r, CompanyService c) =>
            await c.CreateAsync(r.Code ?? "", r.Name ?? "", r.Mst ?? "", r.Address ?? ""))
            .RequireAuthorization(Permissions.CompanyManage);
        g.MapPut("/companies/{id:guid}", async (Guid id, CompanyRequest r, CompanyService c) =>
            await c.UpdateAsync(id, r.Code ?? "", r.Name ?? "", r.Mst ?? "", r.Address ?? ""))
            .RequireAuthorization(Permissions.CompanyManage);
        g.MapDelete("/companies/{id:guid}", async (Guid id, CompanyService c) => await c.DeleteAsync(id))
            .RequireAuthorization(Permissions.CompanyManage);

        // Vai trò và quyền
        g.MapGet("/roles", async (RoleService r) =>
        {
            var list = await r.ListAsync();
            var result = new List<object>();
            foreach (var role in list)
                result.Add(new
                {
                    role.Id, role.Code, role.Name, role.Description,
                    Permissions = (await r.GetPermissionsAsync(role.Id)).Select(p => p.Code).ToArray()
                });
            return result;
        }).RequireAuthorization(Permissions.RoleView);
        g.MapGet("/permissions", async (RoleService r) => await r.ListPermissionsAsync()).RequireAuthorization(Permissions.RoleView);
        g.MapGet("/roles/{id:guid}/permissions", async (Guid id, RoleService r) => await r.GetPermissionsAsync(id))
            .RequireAuthorization(Permissions.RoleView);
        g.MapPost("/roles", async (RoleRequest r, RoleService s) =>
            await s.CreateAsync(r.Code ?? "", r.Name ?? "", r.Description ?? "")).RequireAuthorization(Permissions.RoleManage);
        g.MapPut("/roles/{id:guid}", async (Guid id, RoleRequest r, RoleService s) =>
            await s.UpdateAsync(id, r.Name ?? "", r.Description ?? "")).RequireAuthorization(Permissions.RoleManage);
        g.MapPut("/roles/{id:guid}/permissions", async (Guid id, RolePermissionsRequest r, RoleService s) =>
            await s.SetPermissionsAsync(id, r.Codes ?? [])).RequireAuthorization(Permissions.RoleManage);
        g.MapDelete("/roles/{id:guid}", async (Guid id, RoleService s) => await s.DeleteAsync(id))
            .RequireAuthorization(Permissions.RoleManage);

        // Trạng thái đơn: đổi tên hiển thị và mô tả, mã trạng thái không đổi
        g.MapPut("/order-statuses/{code}", async (string code, OrderStatusRequest r, OrderStatusService s) =>
            await s.UpdateAsync(code, r.Name ?? "", r.Description ?? ""))
            .RequireAuthorization(Permissions.OrderStatusManage);

        // Loại đơn: thêm, sửa, xoá
        g.MapPost("/order-types", async (OrderTypeRequest r, OrderTypeService s) =>
            await s.CreateAsync(r.Code ?? "", r.Name ?? "", r.Description ?? ""))
            .RequireAuthorization(Permissions.OrderTypeManage);
        g.MapPut("/order-types/{id:guid}", async (Guid id, OrderTypeRequest r, OrderTypeService s) =>
            await s.UpdateAsync(id, r.Name ?? "", r.Description ?? ""))
            .RequireAuthorization(Permissions.OrderTypeManage);
        g.MapDelete("/order-types/{id:guid}", async (Guid id, OrderTypeService s) => await s.DeleteAsync(id))
            .RequireAuthorization(Permissions.OrderTypeManage);

        g.MapGet("/orders", async (DateTimeOffset from, DateTimeOffset to, OrderService s) =>
            (await s.ListAsync(from, to, null)).Select(o => o.ToState())).RequireAuthorization(Permissions.OrderViewAll);
        g.MapPost("/orders", async (OrderDetails d, OrderService s, ClaimsPrincipal p) =>
            (await s.CreateAsync(d, p.ToActor())).ToState()).RequireAuthorization(Permissions.OrderCreate);
        g.MapPut("/orders/{id:guid}", async (Guid id, OrderDetails d, OrderService s, ClaimsPrincipal p) =>
            (await s.EditAsync(id, d, p.ToActor())).ToState()).RequireAuthorization(Permissions.OrderEdit);
        g.MapPost("/orders/{id:guid}/assign", async (Guid id, AssignRequest r, OrderService s, ClaimsPrincipal p) =>
            (await s.AssignAsync(id, r.DriverId, p.ToActor())).ToState()).RequireAuthorization(Permissions.OrderAssign);
        g.MapPost("/orders/{id:guid}/cancel", async (Guid id, ReasonRequest r, OrderService s, ClaimsPrincipal p) =>
            (await s.CancelAsync(id, r.Reason ?? "", p.ToActor())).ToState()).RequireAuthorization(Permissions.OrderCancel);
    }

    private static void MapDriver(RouteGroupBuilder g)
    {
        // Đơn của tôi: từ 2 ngày trước tới 30 ngày sau, bỏ đơn đã hủy
        g.MapGet("/orders", async (OrderService s, IClock clock, CheckInOptions opt, ClaimsPrincipal p) =>
            (await s.ListAsync(clock.Now.AddDays(-2), clock.Now.AddDays(30), p.ToActor().Id))
                .Where(o => o.Status != OrderStatus.Cancelled)
                .Select(o => new { order = o.ToState(), checkInOpensAt = o.Details.PickupAt - opt.OpenBefore }));

        g.MapPost("/orders/{id:guid}/accept", async (Guid id, OrderService s, ClaimsPrincipal p) =>
            (await s.AcceptAsync(id, p.ToActor())).ToState()).RequireAuthorization(Permissions.OrderAccept);
        g.MapPost("/orders/{id:guid}/reject", async (Guid id, ReasonRequest r, OrderService s, ClaimsPrincipal p) =>
            (await s.RejectAsync(id, r.Reason ?? "", p.ToActor())).ToState()).RequireAuthorization(Permissions.OrderAccept);

        g.MapPost("/orders/{id:guid}/checkin", (Guid id, IFormFile photo, [FromForm] double? lat, [FromForm] double? lng,
            OrderService s, ClaimsPrincipal p) =>
            Upload(photo, async stream => await s.CheckInAsync(id, stream, Point(lat, lng), p.ToActor())))
            .DisableAntiforgery()   // đã chặn CSRF bằng cookie SameSite=Strict
            .RequireAuthorization(Permissions.OrderCheckIn);
        g.MapPost("/orders/{id:guid}/complete", (Guid id, IFormFile photo, [FromForm] double? lat, [FromForm] double? lng,
            OrderService s, ClaimsPrincipal p) =>
            Upload(photo, async stream => await s.CompleteAsync(id, stream, Point(lat, lng), p.ToActor())))
            .DisableAntiforgery()
            .RequireAuthorization(Permissions.OrderCheckIn);
    }

    private static GeoPoint? Point(double? lat, double? lng) =>
        lat is >= -90 and <= 90 && lng is >= -180 and <= 180 ? new GeoPoint(lat.Value, lng.Value) : null;

    private static async Task<OrderState> Upload(IFormFile photo, Func<Stream, Task<Order>> action)
    {
        await using var stream = photo.OpenReadStream();
        return (await action(stream)).ToState();
    }
}
