using System.Text.Json;
using CheckIn.Application;
using CheckIn.Domain;

namespace CheckIn.Infrastructure.Json;

/// <summary>Lưu ra file JSON: chạy thử ngay, không cần cài SQL Server. Chỉ dùng cho 1 máy chủ.</summary>
public sealed class JsonStore : IOrderRepository, IUserRepository
{
    private sealed record Data(List<User> Users, List<OrderState> Orders);

    private readonly string _path;
    private readonly Data _data;
    private readonly object _gate = new();

    public JsonStore(string path)
    {
        _path = path;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _data = File.Exists(path)
            ? JsonSerializer.Deserialize<Data>(File.ReadAllText(path))!
            : new Data([], []);
    }

    private void Flush()
    {
        File.WriteAllText(_path + ".tmp", JsonSerializer.Serialize(_data));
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
}
