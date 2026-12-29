using CheckIn.Domain;

namespace CheckIn.Application;

/// <summary>Danh mục loại đơn: mã loại đơn dùng chung cho dữ liệu đơn và bảng OrderTypes.</summary>
public sealed class OrderTypeService(IOrderTypeRepository types, IOrderRepository orders)
{
    /// <summary>Tạo các loại đơn chuẩn nếu chưa có. Không ghi đè loại đã sửa tên.</summary>
    public async Task SeedAsync()
    {
        foreach (var t in OrderTypeCatalog.All)
            if (await types.GetByCodeAsync(t.Code) is null)
                await types.SaveAsync(t);
    }

    public Task<IReadOnlyList<OrderTypeInfo>> ListAsync() => types.ListAsync();

    public async Task<OrderTypeInfo> CreateAsync(string code, string name, string description)
    {
        var c = Code(code);
        if (await types.GetByCodeAsync(c) is not null) throw new DomainException("Mã loại đơn đã tồn tại.");
        var list = await types.ListAsync();
        var type = new OrderTypeInfo(Guid.NewGuid(), c, Name(name), (description ?? "").Trim(),
            list.Count == 0 ? 1 : list.Max(x => x.SortOrder) + 1);
        await types.SaveAsync(type);
        return type;
    }

    public async Task UpdateAsync(Guid id, string name, string description)
    {
        var current = await types.GetAsync(id) ?? throw new NotFoundException("Không tìm thấy loại đơn.");
        await types.SaveAsync(current with
        {
            Name = string.IsNullOrWhiteSpace(name) ? current.Name : name.Trim(),
            Description = (description ?? "").Trim()
        });
    }

    /// <summary>Xoá loại đơn. Không xoá được nếu còn đơn nào dùng loại này.</summary>
    public async Task DeleteAsync(Guid id)
    {
        var type = await types.GetAsync(id) ?? throw new NotFoundException("Không tìm thấy loại đơn.");
        var used = await orders.ListAsync(
            new DateTimeOffset(1900, 1, 1, 0, 0, 0, TimeSpan.FromHours(7)),
            new DateTimeOffset(2100, 1, 1, 0, 0, 0, TimeSpan.FromHours(7)), null);
        if (used.Any(o => string.Equals(o.Details.Type, type.Code, StringComparison.OrdinalIgnoreCase)))
            throw new ConflictException("Còn đơn thuộc loại này nên không thể xoá.");
        await types.DeleteAsync(id);
    }

    /// <summary>Kiểm tra mã loại đơn có tồn tại không, dùng khi tạo/sửa đơn.</summary>
    public async Task EnsureExistsAsync(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) throw new DomainException("Thiếu loại đơn.");
        if (await types.GetByCodeAsync(code) is null) throw new DomainException("Loại đơn không tồn tại.");
    }

    private static string Code(string code) =>
        string.IsNullOrWhiteSpace(code) ? throw new DomainException("Thiếu mã loại đơn.") : code.Trim();

    private static string Name(string name) =>
        string.IsNullOrWhiteSpace(name) ? throw new DomainException("Thiếu tên loại đơn.") : name.Trim();
}
