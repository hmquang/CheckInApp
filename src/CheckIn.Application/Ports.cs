using CheckIn.Domain;

namespace CheckIn.Application;

public sealed class NotFoundException(string message) : Exception(message);
public sealed class ConflictException(string? message = null)
    : Exception(message ?? "Đơn vừa được người khác cập nhật. Hãy tải lại trang.");

public interface IOrderRepository
{
    Task<Order?> GetAsync(Guid id);
    /// <summary>Lọc theo khoảng giờ đón [from, to) và tài xế (nếu có).</summary>
    Task<IReadOnlyList<Order>> ListAsync(DateTimeOffset from, DateTimeOffset to, Guid? driverId);
    Task AddAsync(Order order);
    /// <summary>Ném ConflictException nếu Version đã cũ.</summary>
    Task UpdateAsync(Order order);
}

public interface IUserRepository
{
    Task<User?> GetAsync(Guid id);
    Task<User?> FindByPhoneAsync(string phone);
    Task<IReadOnlyList<User>> ListAsync();
    Task SaveAsync(User user);
}

public interface ICompanyRepository
{
    Task<Company?> GetAsync(Guid id);
    Task<Company?> FindByCodeAsync(string code);
    Task<IReadOnlyList<Company>> ListAsync();
    Task SaveAsync(Company company);
    Task DeleteAsync(Guid id);
}

public interface IRoleRepository
{
    Task<Role?> GetAsync(Guid id);
    Task<Role?> FindByCodeAsync(string code);
    Task<IReadOnlyList<Role>> ListAsync();
    Task<IReadOnlyList<Permission>> ListPermissionsAsync(Guid roleId);
    Task SaveAsync(Role role);
    /// <summary>Thay toàn bộ quyền của vai trò.</summary>
    Task SetPermissionsAsync(Guid roleId, IReadOnlyList<Guid> permissionIds);
    Task DeleteAsync(Guid id);
}

public interface IPermissionRepository
{
    Task<Permission?> GetAsync(Guid id);
    Task<Permission?> FindByCodeAsync(string code);
    Task<IReadOnlyList<Permission>> ListAsync();
    Task SaveAsync(Permission permission);
}

public interface IOrderStatusRepository
{
    Task<IReadOnlyList<OrderStatusInfo>> ListAsync();
    Task<OrderStatusInfo?> GetByCodeAsync(string code);
    Task SaveAsync(OrderStatusInfo status);
}

public interface IOrderTypeRepository
{
    Task<IReadOnlyList<OrderTypeInfo>> ListAsync();
    Task<OrderTypeInfo?> GetAsync(Guid id);
    Task<OrderTypeInfo?> GetByCodeAsync(string code);
    Task SaveAsync(OrderTypeInfo type);
    Task DeleteAsync(Guid id);
}

public interface IPhotoStorage
{
    Task<string> SaveAsync(Stream content);
    (Stream Content, string ContentType)? Open(string name);
    void Delete(string name);
}

public interface IPasswordService
{
    string Hash(string password);
    bool Verify(string hash, string password);
}

public interface IClock { DateTimeOffset Now { get; } }

public sealed record CheckInOptions(int OpenMinutesBefore)
{
    public TimeSpan OpenBefore => TimeSpan.FromMinutes(OpenMinutesBefore);
}
