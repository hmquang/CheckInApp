namespace CheckIn.Domain;

/// <summary>Trạng thái của đơn hàng.</summary>
public enum OrderStatus { New, Assigned, Accepted, CheckedIn, Completed, Cancelled }

/// <summary>Trạng thái đơn lưu trong bảng OrderStatuses.</summary>
public sealed record OrderStatusInfo(Guid Id, string Code, string Name, string Description, int SortOrder);

/// <summary>
/// Danh mục trạng thái chuẩn của hệ thống, dùng để tạo bảng OrderStatuses lúc chạy lần đầu.
/// Mã (Code) là khoá nghiệp vụ: dữ liệu đơn cũng lưu mã này.
/// </summary>
public static class OrderStatusCatalog
{
    public static readonly IReadOnlyList<OrderStatusInfo> All =
    [
        new(new("0192f1a0-0000-4000-8000-000000000101"), "New", "Chưa giao", "Đơn vừa tạo, chưa giao cho tài xế", 1),
        new(new("0192f1a0-0000-4000-8000-000000000102"), "Assigned", "Chờ nhận", "Đã giao cho tài xế, chờ tài xế nhận", 2),
        new(new("0192f1a0-0000-4000-8000-000000000103"), "Accepted", "Đã nhận", "Tài xế đã nhận đơn", 3),
        new(new("0192f1a0-0000-4000-8000-000000000104"), "CheckedIn", "Đã check in", "Đã chụp bảng đón, đang chờ đón khách", 4),
        new(new("0192f1a0-0000-4000-8000-000000000105"), "Completed", "Hoàn thành", "Đã đón khách và chụp booking", 5),
        new(new("0192f1a0-0000-4000-8000-000000000106"), "Cancelled", "Đã hủy", "Đơn bị hủy", 6)
    ];

    public static OrderStatusInfo? Find(string code) =>
        All.FirstOrDefault(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase));

    /// <summary>Kiểm tra danh mục khớp với enum, tránh lệch mà không ai biết.</summary>
    public static void EnsureConsistent()
    {
        foreach (var s in Enum.GetValues<OrderStatus>())
            if (!All.Any(x => string.Equals(x.Code, s.ToString(), StringComparison.Ordinal)))
                throw new InvalidOperationException($"Trạng thái '{s}' chưa có trong danh mục OrderStatusCatalog.");
        foreach (var x in All)
            if (!Enum.TryParse<OrderStatus>(x.Code, true, out _))
                throw new InvalidOperationException($"Mã trạng thái '{x.Code}' không khớp với enum OrderStatus.");
    }
}
