using CheckIn.Domain;

namespace CheckIn.Application;

/// <summary>Quản lý vai trò và quyền. Tài khoản có vai trò, vai trò có nhiều quyền.</summary>
public sealed class RoleService(
    IRoleRepository roles, IPermissionRepository permissions, IUserRepository users)
{
    /// <summary>
    /// Tạo danh mục quyền và hai vai trò hệ thống nếu chưa có.
    /// Quyền đã gán cho vai trò không bị đụng tới, nên quản trị có thể tự tuỳ biến.
    /// </summary>
    public async Task SeedAsync()
    {
        foreach (var (code, name) in Permissions.Catalog)
            if (await permissions.FindByCodeAsync(code) is null)
                await permissions.SaveAsync(new Permission(Guid.NewGuid(), code, name));

        var admin = await roles.FindByCodeAsync(RoleCodes.Admin);
        if (admin is null)
        {
            admin = new Role(SystemRoles.AdminId, RoleCodes.Admin, "Quản lý", "Toàn quyền trên hệ thống");
            await roles.SaveAsync(admin);
            await roles.SetPermissionsAsync(admin.Id, await IdsOf(DefaultRolePermissions.Admin));
        }

        var staff = await roles.FindByCodeAsync(RoleCodes.Staff);
        if (staff is null)
        {
            staff = new Role(SystemRoles.StaffId, RoleCodes.Staff, "Nhân viên", "Nhận đơn và hoàn thành chuyến đi");
            await roles.SaveAsync(staff);
            await roles.SetPermissionsAsync(staff.Id, await IdsOf(DefaultRolePermissions.Staff));
        }
    }

    public Task<IReadOnlyList<Role>> ListAsync() => roles.ListAsync();

    public async Task<Role> GetAsync(Guid id) =>
        await roles.GetAsync(id) ?? throw new NotFoundException("Không tìm thấy vai trò.");

    public Task<IReadOnlyList<Permission>> ListPermissionsAsync() => permissions.ListAsync();

    public Task<IReadOnlyList<Permission>> GetPermissionsAsync(Guid roleId) => roles.ListPermissionsAsync(roleId);

    public async Task<Role> CreateAsync(string code, string name, string description)
    {
        var c = Code(code);
        if (await roles.FindByCodeAsync(c) is not null) throw new DomainException("Mã vai trò đã tồn tại.");
        var role = new Role(Guid.NewGuid(), c, Name(name), (description ?? "").Trim());
        await roles.SaveAsync(role);
        return role;
    }

    public async Task UpdateAsync(Guid id, string name, string description)
    {
        var role = await GetAsync(id);
        await roles.SaveAsync(role with { Name = Name(name), Description = (description ?? "").Trim() });
    }

    /// <summary>
    /// Gán quyền cho vai trò. Vai trò quản lý luôn giữ quyền vào trang quản lý, xem và gán quyền,
    /// nếu không sẽ tự khoá màn hình vai trò và không sửa lại được.
    /// </summary>
    public async Task SetPermissionsAsync(Guid roleId, IReadOnlyList<string> codes)
    {
        var role = await GetAsync(roleId);
        var set = codes.Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().ToList();
        if (role.Code == RoleCodes.Admin)
        {
            foreach (var keep in new[] { Permissions.PageAdmin, Permissions.RoleView, Permissions.RoleManage })
                if (!set.Contains(keep)) set.Add(keep);
        }
        await roles.SetPermissionsAsync(roleId, await IdsOf(set));
    }

    public async Task DeleteAsync(Guid id)
    {
        var role = await GetAsync(id);
        if (role.Code is RoleCodes.Admin or RoleCodes.Staff)
            throw new ConflictException("Không thể xoá vai trò hệ thống.");
        if ((await users.ListAsync()).Any(u => u.RoleId == id))
            throw new ConflictException("Vai trò còn tài khoản nên không thể xoá.");
        await roles.DeleteAsync(id);
    }

    /// <summary>Vai trò này có quyền không.</summary>
    public async Task<bool> HasPermissionAsync(Guid roleId, string code) =>
        (await roles.ListPermissionsAsync(roleId)).Any(p => p.Code == code);

    /// <summary>Vai trò quản lý: có quyền vào trang quản lý.</summary>
    public Task<bool> IsManagerAsync(Guid roleId) => HasPermissionAsync(roleId, Permissions.PageAdmin);

    private async Task<IReadOnlyList<Guid>> IdsOf(IReadOnlyList<string> codes)
    {
        var ids = new List<Guid>();
        foreach (var code in codes)
        {
            var p = await permissions.FindByCodeAsync(code);
            if (p is null) throw new DomainException($"Quyền không tồn tại: {code}");
            ids.Add(p.Id);
        }
        return ids;
    }

    private static string Code(string code) =>
        string.IsNullOrWhiteSpace(code) ? throw new DomainException("Thiếu mã vai trò.") : code.Trim().ToUpperInvariant();

    private static string Name(string name) =>
        string.IsNullOrWhiteSpace(name) ? throw new DomainException("Thiếu tên vai trò.") : name.Trim();
}
