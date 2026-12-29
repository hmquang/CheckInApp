using System.Text.Json;
using CheckIn.Application;
using CheckIn.Domain;

namespace CheckIn.Infrastructure.Json;

/// <summary>Lưu ra file JSON: chạy thử ngay, không cần cài SQL Server. Chỉ dùng cho 1 máy chủ.</summary>
public sealed class JsonStore : IOrderRepository, IUserRepository, ICompanyRepository, IRoleRepository, IPermissionRepository, IOrderStatusRepository, IOrderTypeRepository
{
    private sealed class Data
    {
        public List<User> Users { get; set; } = [];
        public List<Company> Companies { get; set; } = [];
        public List<Role> Roles { get; set; } = [];
        public List<Permission> Permissions { get; set; } = [];
        public List<RolePermission> RolePermissions { get; set; } = [];
        public List<OrderStatusInfo> OrderStatuses { get; set; } = [];
        public List<OrderTypeInfo> OrderTypes { get; set; } = [];
        public List<OrderState> Orders { get; set; } = [];
    }

    private sealed record RolePermission(Guid RoleId, Guid PermissionId);

    // Dữ liệu cũ: tài khoản lưu trạng thái bằng boolean "Active" và vai trò bằng số (0 = Quản lý, 1 = Tài xế).
    private sealed class LegacyUser { public Guid Id { get; set; } public bool Active { get; set; } public int Role { get; set; } }
    private sealed class LegacyData { public List<LegacyUser>? Users { get; set; } }

    private readonly string _path;
    private readonly Data _data;
    private readonly object _gate = new();

    // Trạng thái đơn lưu dạng chuỗi cho dễ đọc trong file
    private static readonly JsonSerializerOptions Json = new() { Converters = { new OrderStatusConverter() } };

    public JsonStore(string path)
    {
        _path = path;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var raw = File.Exists(path) ? File.ReadAllText(path) : null;
        _data = raw is null ? new Data() : JsonSerializer.Deserialize<Data>(raw, Json)!;
        _data.Users ??= [];
        _data.Companies ??= [];
        _data.Roles ??= [];
        _data.Permissions ??= [];
        _data.RolePermissions ??= [];
        _data.OrderStatuses ??= [];
        _data.OrderTypes ??= [];
        _data.Orders ??= [];
        Migrate(raw);
    }

    /// <summary>
    /// Sửa dữ liệu cũ cho khớp cấu trúc hiện tại:
    /// tài khoản tạo trước khi có bảng Company thì chưa có CompanyId (gán công ty mặc định),
    /// trạng thái cũ là boolean "Active" nên false nghĩa là đã bị chặn,
    /// vai trò cũ là enum (0 = Quản lý, 1 = Tài xế) nên ánh xạ sang Id của vai trò hệ thống.
    /// </summary>
    private void Migrate(string? raw)
    {
        var changed = false;

        if (_data.Users.Any(u => u.CompanyId == Guid.Empty || _data.Companies.All(c => c.Id != u.CompanyId)))
        {
            var company = _data.Companies.FirstOrDefault(c => string.Equals(c.Code, Company.DefaultCode, StringComparison.OrdinalIgnoreCase))
                         ?? new Company(Guid.NewGuid(), Company.NormalizeCode(Company.DefaultCode), Company.DefaultName, "", "");
            if (!_data.Companies.Contains(company)) { _data.Companies.Add(company); changed = true; }
            _data.Users = _data.Users
                .Select(u => _data.Companies.All(c => c.Id != u.CompanyId) ? u with { CompanyId = company.Id } : u)
                .ToList();
            changed = true;
        }

        if (raw is not null && raw.Contains("\"Active\":", StringComparison.Ordinal))
        {
            var legacy = JsonSerializer.Deserialize<LegacyData>(raw);
            _data.Users = _data.Users.Select(u =>
            {
                var old = legacy?.Users?.FirstOrDefault(x => x.Id == u.Id);
                return old is not null && !old.Active && u.Status == AccountStatus.Active
                    ? u with { Status = AccountStatus.Blocked }
                    : u;
            }).ToList();
            changed = true;
        }

        if (_data.Users.Any(u => u.RoleId == Guid.Empty))
        {
            var legacy = raw is not null ? JsonSerializer.Deserialize<LegacyData>(raw) : null;
            _data.Users = _data.Users.Select(u =>
            {
                if (u.RoleId != Guid.Empty) return u;
                var old = legacy?.Users?.FirstOrDefault(x => x.Id == u.Id);
                // Role cũ: 0 = Quản lý, 1 = Tài xế. Không rõ thì cho quyền tối thiểu.
                var roleId = old is { Role: 0 } ? SystemRoles.AdminId : SystemRoles.StaffId;
                return u with { RoleId = roleId };
            }).ToList();
            changed = true;
        }

        if (changed) Flush();
    }

    private void Flush()
    {
        File.WriteAllText(_path + ".tmp", JsonSerializer.Serialize(_data, Json));
        File.Move(_path + ".tmp", _path, overwrite: true);
    }

    Task<Order?> IOrderRepository.GetAsync(Guid id)
    {
        lock (_gate)
        {
            var s = _data.Orders.Find(o => o.Id == id);
            return Task.FromResult(s is null ? null : Order.Restore(s));
        }
    }

    Task<IReadOnlyList<Order>> IOrderRepository.ListAsync(DateTimeOffset from, DateTimeOffset to, Guid? driverId)
    {
        lock (_gate)
            return Task.FromResult<IReadOnlyList<Order>>(_data.Orders
                .Where(o => o.Details.PickupAt >= from && o.Details.PickupAt < to)
                .Where(o => driverId is null || o.DriverId == driverId)
                .OrderBy(o => o.Details.PickupAt)
                .Select(Order.Restore).ToList());
    }

    Task IOrderRepository.AddAsync(Order order)
    {
        lock (_gate) { _data.Orders.Add(order.ToState()); Flush(); }
        return Task.CompletedTask;
    }

    Task IOrderRepository.UpdateAsync(Order order)
    {
        lock (_gate)
        {
            var i = _data.Orders.FindIndex(o => o.Id == order.Id);
            if (i < 0 || _data.Orders[i].Version != order.Version) throw new ConflictException();
            _data.Orders[i] = order.ToState() with { Version = order.Version + 1 };
            Flush();
        }
        return Task.CompletedTask;
    }

    Task<User?> IUserRepository.GetAsync(Guid id)
    {
        lock (_gate) return Task.FromResult(_data.Users.Find(u => u.Id == id));
    }

    Task<User?> IUserRepository.FindByPhoneAsync(string phone)
    {
        lock (_gate) return Task.FromResult(_data.Users.Find(u => u.Phone == phone));
    }

    Task<IReadOnlyList<User>> IUserRepository.ListAsync()
    {
        lock (_gate) return Task.FromResult<IReadOnlyList<User>>([.. _data.Users]);
    }

    Task IUserRepository.SaveAsync(User user)
    {
        lock (_gate)
        {
            _data.Users.RemoveAll(u => u.Id == user.Id);
            _data.Users.Add(user);
            Flush();
        }
        return Task.CompletedTask;
    }

    Task<Company?> ICompanyRepository.GetAsync(Guid id)
    {
        lock (_gate) return Task.FromResult(_data.Companies.Find(c => c.Id == id));
    }

    Task<Company?> ICompanyRepository.FindByCodeAsync(string code)
    {
        lock (_gate) return Task.FromResult(_data.Companies.Find(c => string.Equals(c.Code, code, StringComparison.OrdinalIgnoreCase)));
    }

    Task<IReadOnlyList<Company>> ICompanyRepository.ListAsync()
    {
        lock (_gate) return Task.FromResult<IReadOnlyList<Company>>([.. _data.Companies]);
    }

    Task ICompanyRepository.SaveAsync(Company company)
    {
        lock (_gate)
        {
            _data.Companies.RemoveAll(c => c.Id == company.Id);
            _data.Companies.Add(company);
            Flush();
        }
        return Task.CompletedTask;
    }

    Task ICompanyRepository.DeleteAsync(Guid id)
    {
        lock (_gate)
        {
            _data.Companies.RemoveAll(c => c.Id == id);
            Flush();
        }
        return Task.CompletedTask;
    }

    Task<Role?> IRoleRepository.GetAsync(Guid id)
    {
        lock (_gate) return Task.FromResult(_data.Roles.Find(r => r.Id == id));
    }

    Task<Role?> IRoleRepository.FindByCodeAsync(string code)
    {
        lock (_gate) return Task.FromResult(_data.Roles.Find(r => string.Equals(r.Code, code, StringComparison.OrdinalIgnoreCase)));
    }

    Task<IReadOnlyList<Role>> IRoleRepository.ListAsync()
    {
        lock (_gate) return Task.FromResult<IReadOnlyList<Role>>([.. _data.Roles]);
    }

    Task<IReadOnlyList<Permission>> IRoleRepository.ListPermissionsAsync(Guid roleId)
    {
        lock (_gate)
        {
            var ids = _data.RolePermissions.Where(rp => rp.RoleId == roleId).Select(rp => rp.PermissionId).ToHashSet();
            return Task.FromResult<IReadOnlyList<Permission>>([.. _data.Permissions.Where(p => ids.Contains(p.Id))]);
        }
    }

    Task IRoleRepository.SaveAsync(Role role)
    {
        lock (_gate)
        {
            _data.Roles.RemoveAll(r => r.Id == role.Id);
            _data.Roles.Add(role);
            Flush();
        }
        return Task.CompletedTask;
    }

    Task IRoleRepository.SetPermissionsAsync(Guid roleId, IReadOnlyList<Guid> permissionIds)
    {
        lock (_gate)
        {
            _data.RolePermissions.RemoveAll(rp => rp.RoleId == roleId);
            foreach (var id in permissionIds) _data.RolePermissions.Add(new RolePermission(roleId, id));
            Flush();
        }
        return Task.CompletedTask;
    }

    Task IRoleRepository.DeleteAsync(Guid id)
    {
        lock (_gate)
        {
            _data.Roles.RemoveAll(r => r.Id == id);
            _data.RolePermissions.RemoveAll(rp => rp.RoleId == id);
            Flush();
        }
        return Task.CompletedTask;
    }

    Task<Permission?> IPermissionRepository.GetAsync(Guid id)
    {
        lock (_gate) return Task.FromResult(_data.Permissions.Find(p => p.Id == id));
    }

    Task<Permission?> IPermissionRepository.FindByCodeAsync(string code)
    {
        lock (_gate) return Task.FromResult(_data.Permissions.Find(p => string.Equals(p.Code, code, StringComparison.OrdinalIgnoreCase)));
    }

    Task<IReadOnlyList<Permission>> IPermissionRepository.ListAsync()
    {
        lock (_gate) return Task.FromResult<IReadOnlyList<Permission>>([.. _data.Permissions]);
    }

    Task IPermissionRepository.SaveAsync(Permission permission)
    {
        lock (_gate)
        {
            _data.Permissions.RemoveAll(p => p.Id == permission.Id);
            _data.Permissions.Add(permission);
            Flush();
        }
        return Task.CompletedTask;
    }

    Task<IReadOnlyList<OrderStatusInfo>> IOrderStatusRepository.ListAsync()
    {
        lock (_gate)
            return Task.FromResult<IReadOnlyList<OrderStatusInfo>>([.. _data.OrderStatuses.OrderBy(s => s.SortOrder)]);
    }

    Task<OrderStatusInfo?> IOrderStatusRepository.GetByCodeAsync(string code)
    {
        lock (_gate)
            return Task.FromResult(_data.OrderStatuses.Find(s => string.Equals(s.Code, code, StringComparison.OrdinalIgnoreCase)));
    }

    Task IOrderStatusRepository.SaveAsync(OrderStatusInfo status)
    {
        lock (_gate)
        {
            _data.OrderStatuses.RemoveAll(s => s.Id == status.Id);
            _data.OrderStatuses.Add(status);
            Flush();
        }
        return Task.CompletedTask;
    }

    Task<IReadOnlyList<OrderTypeInfo>> IOrderTypeRepository.ListAsync()
    {
        lock (_gate)
            return Task.FromResult<IReadOnlyList<OrderTypeInfo>>([.. _data.OrderTypes.OrderBy(t => t.SortOrder)]);
    }

    Task<OrderTypeInfo?> IOrderTypeRepository.GetAsync(Guid id)
    {
        lock (_gate) return Task.FromResult(_data.OrderTypes.Find(t => t.Id == id));
    }

    Task<OrderTypeInfo?> IOrderTypeRepository.GetByCodeAsync(string code)
    {
        lock (_gate)
            return Task.FromResult(_data.OrderTypes.Find(t => string.Equals(t.Code, code, StringComparison.OrdinalIgnoreCase)));
    }

    Task IOrderTypeRepository.SaveAsync(OrderTypeInfo type)
    {
        lock (_gate)
        {
            _data.OrderTypes.RemoveAll(t => t.Id == type.Id);
            _data.OrderTypes.Add(type);
            Flush();
        }
        return Task.CompletedTask;
    }

    Task IOrderTypeRepository.DeleteAsync(Guid id)
    {
        lock (_gate)
        {
            _data.OrderTypes.RemoveAll(t => t.Id == id);
            Flush();
        }
        return Task.CompletedTask;
    }
}
