using CheckIn.Domain;

namespace CheckIn.Application;

public sealed class OrderService(
    IOrderRepository orders, IUserRepository users, IRoleRepository roles, OrderTypeService types,
    IPhotoStorage photos, IClock clock, CheckInOptions options)
{
    public Task<IReadOnlyList<Order>> ListAsync(DateTimeOffset from, DateTimeOffset to, Guid? driverId) =>
        orders.ListAsync(from, to, driverId);

    public async Task<Order> GetAsync(Guid id) =>
        await orders.GetAsync(id) ?? throw new NotFoundException("Không tìm thấy đơn.");

    public async Task<Order> CreateAsync(OrderDetails details, Actor by)
    {
        await types.EnsureExistsAsync(details.Type);
        var code = $"DH{details.PickupAt.ToOffset(TimeSpan.FromHours(7)):yyMMdd}-{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}";
        var order = Order.Create(code, details, by, clock.Now);
        await orders.AddAsync(order);
        return order;
    }

    public async Task<Order> EditAsync(Guid id, OrderDetails details, Actor by)
    {
        await types.EnsureExistsAsync(details.Type);
        return await ChangeAsync(id, o => o.Edit(details, by, clock.Now));
    }

    public async Task<Order> AssignAsync(Guid id, Guid driverId, Actor by)
    {
        var driver = await users.GetAsync(driverId);
        if (driver is null || !driver.Status.CanTakeOrder())
            throw new DomainException("Tài xế không nhận được đơn: không hoạt động, đã bị chặn hoặc đã rời khỏi nhóm.");
        if (!await CanTakeOrder(driver.RoleId))
            throw new DomainException("Tài xế không có quyền nhận đơn.");
        return await ChangeAsync(id, o => o.Assign(driver.Id, driver.Name, by, clock.Now));
    }

    public Task<Order> CancelAsync(Guid id, string reason, Actor by) =>
        ChangeAsync(id, o => o.Cancel(by, reason, clock.Now));

    /// <summary>Tài xế chỉ nhận đơn mới khi đang hoạt động và có quyền nhận đơn; đơn đang có vẫn hoàn thành được.</summary>
    public async Task<Order> AcceptAsync(Guid id, Actor driver)
    {
        var user = await users.GetAsync(driver.Id);
        if (user is null || !user.Status.CanTakeOrder())
            throw new DomainException("Tài khoản không hoạt động nên không nhận được đơn mới.");
        if (!await CanTakeOrder(user.RoleId))
            throw new DomainException("Tài khoản không có quyền nhận đơn.");
        return await ChangeAsync(id, o => o.Accept(driver, clock.Now));
    }

    private async Task<bool> CanTakeOrder(Guid roleId) =>
        (await roles.ListPermissionsAsync(roleId)).Any(p => p.Code == Permissions.OrderAccept);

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
