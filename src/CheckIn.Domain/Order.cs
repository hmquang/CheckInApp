namespace CheckIn.Domain;

public sealed class DomainException(string message) : Exception(message);

public sealed record OrderDetails(
    string CustomerName, string CustomerPhone, DateTimeOffset PickupAt,
    string PickupPlace, string DropoffPlace, string FlightNo, string VehicleType,
    string Type, string Note);

public sealed record GeoPoint(double Latitude, double Longitude);

public sealed record OrderEvent(DateTimeOffset At, Guid ActorId, string ActorName, string Action,
    string? Note = null, GeoPoint? Location = null);

public sealed record Actor(Guid Id, string Name);

/// <summary>Ảnh chụp toàn bộ trạng thái, dùng để tầng lưu trữ đọc/ghi.</summary>
public sealed record OrderState(
    Guid Id, string Code, OrderDetails Details, OrderStatus Status, Guid? DriverId,
    string? CheckInPhoto, DateTimeOffset? CheckedInAt,
    string? BookingPhoto, DateTimeOffset? CompletedAt,
    int Version, List<OrderEvent> History);

/// <summary>
/// Mọi quy tắc chuyển trạng thái nằm ở đây:
/// New -> Assigned -> Accepted -> CheckedIn -> Completed
/// </summary>
public sealed class Order
{
    private OrderState _s;
    private Order(OrderState s) => _s = s;

    public Guid Id => _s.Id;
    public Guid? DriverId => _s.DriverId;
    public OrderStatus Status => _s.Status;
    public OrderDetails Details => _s.Details;
    public int Version => _s.Version;

    public static Order Restore(OrderState state) => new(state with { History = [.. state.History] });
    public OrderState ToState() => _s with { History = [.. _s.History] };

    public static Order Create(string code, OrderDetails details, Actor by, DateTimeOffset now)
    {
        Validate(details);
        var order = new Order(new OrderState(Guid.NewGuid(), code, details, OrderStatus.New,
            null, null, null, null, null, 0, []));
        order.Log(by, "Tạo đơn", now);
        return order;
    }

    public void Edit(OrderDetails details, Actor by, DateTimeOffset now)
    {
        Require("sửa đơn", OrderStatus.New, OrderStatus.Assigned, OrderStatus.Accepted);
        Validate(details);
        // Đổi giờ hoặc điểm đón thì tài xế phải xác nhận lại
        var mustReconfirm = _s.Status == OrderStatus.Accepted &&
            (details.PickupAt != _s.Details.PickupAt || details.PickupPlace != _s.Details.PickupPlace);
        _s = _s with { Details = details, Status = mustReconfirm ? OrderStatus.Assigned : _s.Status };
        Log(by, mustReconfirm ? "Sửa giờ/điểm đón, chờ tài xế nhận lại" : "Sửa đơn", now);
    }

    public void Assign(Guid driverId, string driverName, Actor by, DateTimeOffset now)
    {
        Require("giao đơn", OrderStatus.New, OrderStatus.Assigned, OrderStatus.Accepted);
        _s = _s with { DriverId = driverId, Status = OrderStatus.Assigned };
        Log(by, $"Giao cho {driverName}", now);
    }

    public void Accept(Actor driver, DateTimeOffset now)
    {
        RequireDriver(driver);
        Require("nhận đơn", OrderStatus.Assigned);
        _s = _s with { Status = OrderStatus.Accepted };
        Log(driver, "Nhận đơn", now);
    }

    public void Reject(Actor driver, string reason, DateTimeOffset now)
    {
        RequireDriver(driver);
        Require("từ chối đơn", OrderStatus.Assigned);
        _s = _s with { Status = OrderStatus.New, DriverId = null };
        Log(driver, "Từ chối đơn", now, reason);
    }

    public void EnsureCanCheckIn(Actor driver, DateTimeOffset now, TimeSpan openBefore)
    {
        RequireDriver(driver);
        Require("check in", OrderStatus.Accepted);
        if (now < _s.Details.PickupAt - openBefore)
            throw new DomainException($"Chưa tới giờ check in (mở trước giờ đón {openBefore.TotalMinutes:0} phút).");
    }

    public void CheckIn(Actor driver, string photo, GeoPoint? location, DateTimeOffset now, TimeSpan openBefore)
    {
        EnsureCanCheckIn(driver, now, openBefore);
        _s = _s with { Status = OrderStatus.CheckedIn, CheckInPhoto = photo, CheckedInAt = now };
        Log(driver, "Check in (ảnh bảng đón)", now, location: location);
    }

    public void EnsureCanComplete(Actor driver)
    {
        RequireDriver(driver);
        Require("hoàn thành đơn", OrderStatus.CheckedIn);
    }

    public void Complete(Actor driver, string photo, GeoPoint? location, DateTimeOffset now)
    {
        EnsureCanComplete(driver);
        _s = _s with { Status = OrderStatus.Completed, BookingPhoto = photo, CompletedAt = now };
        Log(driver, "Đã đón khách (ảnh booking), hoàn thành", now, location: location);
    }

    public void Cancel(Actor by, string reason, DateTimeOffset now)
    {
        Require("hủy đơn", OrderStatus.New, OrderStatus.Assigned, OrderStatus.Accepted, OrderStatus.CheckedIn);
        _s = _s with { Status = OrderStatus.Cancelled };
        Log(by, "Hủy đơn", now, reason);
    }

    private void Require(string action, params OrderStatus[] allowed)
    {
        if (!allowed.Contains(_s.Status))
            throw new DomainException($"Không thể {action} khi đơn đang ở trạng thái hiện tại. Hãy tải lại trang.");
    }

    private void RequireDriver(Actor driver)
    {
        if (_s.DriverId != driver.Id) throw new DomainException("Đơn này không được giao cho bạn.");
    }

    private static void Validate(OrderDetails d)
    {
        if (string.IsNullOrWhiteSpace(d.CustomerName)) throw new DomainException("Thiếu tên khách.");
        if (string.IsNullOrWhiteSpace(d.PickupPlace)) throw new DomainException("Thiếu điểm đón.");
        if (string.IsNullOrWhiteSpace(d.DropoffPlace)) throw new DomainException("Thiếu điểm trả.");
        if (d.PickupAt == default) throw new DomainException("Thiếu giờ đón.");
        if (string.IsNullOrWhiteSpace(d.Type)) throw new DomainException("Thiếu loại đơn.");
    }

    private void Log(Actor by, string action, DateTimeOffset now, string? note = null, GeoPoint? location = null) =>
        _s.History.Add(new OrderEvent(now, by.Id, by.Name, action, note, location));
}
