using CheckIn.Domain;

namespace CheckIn.Application;

/// <summary>Danh mục trạng thái đơn: mã trạng thái dùng chung cho dữ liệu đơn và bảng OrderStatuses.</summary>
public sealed class OrderStatusService(IOrderStatusRepository statuses)
{
    /// <summary>Tạo các trạng thái chuẩn nếu chưa có. Không ghi đè trạng thái đã sửa tên.</summary>
    public async Task SeedAsync()
    {
        OrderStatusCatalog.EnsureConsistent();
        foreach (var s in OrderStatusCatalog.All)
            if (await statuses.GetByCodeAsync(s.Code) is null)
                await statuses.SaveAsync(s);
    }

    public Task<IReadOnlyList<OrderStatusInfo>> ListAsync() => statuses.ListAsync();

    /// <summary>Đổi tên hiển thị và mô tả của trạng thái. Mã trạng thái không đổi.</summary>
    public async Task UpdateAsync(string code, string name, string description)
    {
        var current = await statuses.GetByCodeAsync(code) ?? throw new NotFoundException("Không tìm thấy trạng thái đơn.");
        await statuses.SaveAsync(current with
        {
            Name = string.IsNullOrWhiteSpace(name) ? current.Name : name.Trim(),
            Description = (description ?? "").Trim()
        });
    }
}
