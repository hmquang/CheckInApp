using CheckIn.Domain;

namespace CheckIn.Application;

public sealed class NotFoundException(string message) : Exception(message);
public sealed class ConflictException() : Exception("Đơn vừa được người khác cập nhật. Hãy tải lại trang.");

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
