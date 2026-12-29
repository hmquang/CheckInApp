using CheckIn.Domain;

namespace CheckIn.Application;

public sealed class OrderService(
    IOrderRepository orders, IUserRepository users, IPhotoStorage photos, IClock clock, CheckInOptions options)
{
    public Task<IReadOnlyList<Order>> ListAsync(DateTimeOffset from, DateTimeOffset to, Guid? driverId) =>
        orders.ListAsync(from, to, driverId);

    public async Task<Order> GetAsync(Guid id) =>
        await orders.GetAsync(id) ?? throw new NotFoundException("Không tìm thấy đơn.");

    public async Task<Order> CreateAsync(OrderDetails details, Actor by)
    {
        var code = $"DH{details.PickupAt.ToOffset(TimeSpan.FromHours(7)):yyMMdd}-{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}";
        var order = Order.Create(code, details, by, clock.Now);
        await orders.AddAsync(order);
        return order;
    }

    public Task<Order> EditAsync(Guid id, OrderDetails details, Actor by) =>
        ChangeAsync(id, o => o.Edit(details, by, clock.Now));

    public async Task<Order> AssignAsync(Guid id, Guid driverId, Actor by)
    {
        var driver = await users.GetAsync(driverId);
        if (driver is not { Role: Role.Driver, Active: true })
            throw new DomainException("Tài xế không hợp lệ hoặc đã bị khóa.");
        return await ChangeAsync(id, o => o.Assign(driver.Id, driver.Name, by, clock.Now));
    }

    public Task<Order> CancelAsync(Guid id, string reason, Actor by) =>
        ChangeAsync(id, o => o.Cancel(by, reason, clock.Now));

    public Task<Order> AcceptAsync(Guid id, Actor driver) =>
        ChangeAsync(id, o => o.Accept(driver, clock.Now));

    public Task<Order> RejectAsync(Guid id, string reason, Actor driver) =>
        ChangeAsync(id, o => o.Reject(driver, reason, clock.Now));

    public Task<Order> CheckInAsync(Guid id, Stream photo, GeoPoint? location, Actor driver) =>
        ChangeWithPhotoAsync(id, photo,
            o => o.EnsureCanCheckIn(driver, clock.Now, options.OpenBefore),
            (o, name) => o.CheckIn(driver, name, location, clock.Now, options.OpenBefore));

    public Task<Order> CompleteAsync(Guid id, Stream photo, GeoPoint? location, Actor driver) =>
        ChangeWithPhotoAsync(id, photo,
            o => o.EnsureCanComplete(driver),
            (o, name) => o.Complete(driver, name, location, clock.Now));

    private async Task<Order> ChangeAsync(Guid id, Action<Order> change)
    {
        var order = await GetAsync(id);
        change(order);
        await orders.UpdateAsync(order);
        return order;
    }

    // Kiểm tra quy tắc trước khi lưu ảnh; nếu ghi đơn lỗi thì xóa ảnh để không rác.
    private async Task<Order> ChangeWithPhotoAsync(Guid id, Stream photo, Action<Order> ensure, Action<Order, string> apply)
    {
        var order = await GetAsync(id);
        ensure(order);
        var name = await photos.SaveAsync(photo);
        try
        {
            apply(order, name);
            await orders.UpdateAsync(order);
        }
        catch
        {
            photos.Delete(name);
            throw;
        }
        return order;
    }
}
