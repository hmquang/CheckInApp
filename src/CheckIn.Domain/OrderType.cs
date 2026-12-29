namespace CheckIn.Domain;

/// <summary>Loại đơn lưu trong bảng OrderTypes.</summary>
public sealed record OrderTypeInfo(Guid Id, string Code, string Name, string Description, int SortOrder);

/// <summary>
/// Danh mục loại đơn chuẩn, dùng để tạo bảng OrderTypes lúc chạy lần đầu.
/// Mã (Code) là khoá nghiệp vụ: dữ liệu đơn cũng lưu mã này.
/// </summary>
public static class OrderTypeCatalog
{
    public static readonly IReadOnlyList<OrderTypeInfo> All =
    [
        new(new("0192f1a0-0000-4000-8000-000000000201"), "AirportPickup", "Đón sân bay",
            "Khách đi từ sân bay về khách sạn hoặc nhà", 1),
        new(new("0192f1a0-0000-4000-8000-000000000202"), "AirportDropoff", "Trả sân bay",
            "Đưa khách ra sân bay", 2),
        new(new("0192f1a0-0000-4000-8000-000000000203"), "City", "Nội thành",
            "Đi trong thành phố, không qua sân bay", 3),
        new(new("0192f1a0-0000-4000-8000-000000000204"), "RoundTrip", "Đi và về",
            "Đón khách rồi quay lại", 4)
    ];

    public static OrderTypeInfo? Find(string code) =>
        All.FirstOrDefault(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase));
}
