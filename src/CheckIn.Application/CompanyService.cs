using CheckIn.Domain;

namespace CheckIn.Application;

/// <summary>Quản lý danh sách công ty. Mọi tài khoản đều phải thuộc một công ty.</summary>
public sealed class CompanyService(ICompanyRepository companies, IUserRepository users)
{
    public Task<IReadOnlyList<Company>> ListAsync() => companies.ListAsync();

    public async Task<Company> GetAsync(Guid id) =>
        await companies.GetAsync(id) ?? throw new NotFoundException("Không tìm thấy công ty.");

    public async Task<Company> CreateAsync(string code, string name, string mst, string address)
    {
        var company = new Company(Guid.NewGuid(), Code(code), Name(name), (mst ?? "").Trim(), (address ?? "").Trim());
        if (await companies.FindByCodeAsync(company.Code) is not null)
            throw new DomainException("Mã công ty đã tồn tại.");
        await companies.SaveAsync(company);
        return company;
    }

    public async Task UpdateAsync(Guid id, string code, string name, string mst, string address)
    {
        var current = await GetAsync(id);
        var newCode = Code(code);
        if (newCode != current.Code && await companies.FindByCodeAsync(newCode) is not null)
            throw new DomainException("Mã công ty đã tồn tại.");
        await companies.SaveAsync(current with
        {
            Code = newCode,
            Name = Name(name),
            Mst = (mst ?? "").Trim(),
            Address = (address ?? "").Trim()
        });
    }

    public async Task DeleteAsync(Guid id)
    {
        await GetAsync(id);
        if ((await users.ListAsync()).Any(u => u.CompanyId == id))
            throw new ConflictException("Công ty còn tài khoản nên không thể xóa. Hãy chuyển tài khoản sang công ty khác trước.");
        await companies.DeleteAsync(id);
    }

    /// <summary>Lấy công ty mặc định, tạo mới nếu chưa có (dùng cho tài khoản quản lý đầu tiên).</summary>
    public async Task<Company> EnsureDefaultAsync() =>
        await companies.FindByCodeAsync(Company.DefaultCode)
        ?? await CreateAsync(Company.DefaultCode, Company.DefaultName, "", "");

    private static string Code(string code) =>
        string.IsNullOrWhiteSpace(code) ? throw new DomainException("Thiếu mã công ty.") : Company.NormalizeCode(code);

    private static string Name(string name) =>
        string.IsNullOrWhiteSpace(name) ? throw new DomainException("Thiếu tên công ty.") : name.Trim();
}
