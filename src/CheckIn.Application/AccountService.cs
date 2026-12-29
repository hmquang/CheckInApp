using CheckIn.Domain;

namespace CheckIn.Application;

public sealed class AccountService(
    IUserRepository users, ICompanyRepository companies, IRoleRepository roles, IPasswordService passwords)
{
    public async Task<User?> LoginAsync(string phone, string password)
    {
        var user = await users.FindByPhoneAsync(phone.Trim());
        if (user is null || !passwords.Verify(user.PasswordHash, password)) return null;
        if (!user.Status.CanLogin())
            throw new DomainException(user.Status == AccountStatus.Left
                ? "Tài khoản đã rời khỏi nhóm."
                : "Tài khoản đã bị chặn.");
        return user;
    }

    public Task<IReadOnlyList<User>> ListAsync() => users.ListAsync();

    public async Task<User> CreateAsync(string name, string phone, string password, Guid roleId, Guid companyId)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(phone))
            throw new DomainException("Thiếu tên hoặc số điện thoại.");
        CheckPassword(password);
        if (await users.FindByPhoneAsync(phone.Trim()) is not null)
            throw new DomainException("Số điện thoại đã có tài khoản.");
        await EnsureCompany(companyId);
        await EnsureRole(roleId);
        var user = new User(Guid.NewGuid(), name.Trim(), phone.Trim(), passwords.Hash(password),
            roleId, AccountStatus.Active, companyId);
        await users.SaveAsync(user);
        return user;
    }

    /// <summary>Chuyển tài khoản sang công ty khác.</summary>
    public async Task SetCompanyAsync(Guid id, Guid companyId)
    {
        var user = await Staff(id);
        await EnsureCompany(companyId);
        await users.SaveAsync(user with { CompanyId = companyId });
    }

    /// <summary>Đổi trạng thái tài khoản (đang hoạt động / không hoạt động / bị chặn / ra khỏi nhóm).</summary>
    public async Task SetStatusAsync(Guid id, AccountStatus status)
    {
        var user = await Staff(id);
        await users.SaveAsync(user with { Status = status });
    }

    public async Task ResetPasswordAsync(Guid id, string password)
    {
        CheckPassword(password);
        var user = await Staff(id);
        await users.SaveAsync(user with { PasswordHash = passwords.Hash(password) });
    }

    /// <summary>Tài khoản nhân viên. Không thao tác lên tài khoản có vai trò quản lý (kể cả chính mình).</summary>
    private async Task<User> Staff(Guid id)
    {
        var user = await users.GetAsync(id) ?? throw new NotFoundException("Không tìm thấy tài khoản.");
        if (await IsManager(user.RoleId)) throw new NotFoundException("Không tìm thấy tài khoản nhân viên.");
        return user;
    }

    private async Task<bool> IsManager(Guid roleId) =>
        (await roles.ListPermissionsAsync(roleId)).Any(p => p.Code == Permissions.PageAdmin);

    /// <summary>Mọi tài khoản đều phải có công ty hợp lệ.</summary>
    private async Task EnsureCompany(Guid companyId)
    {
        if (companyId == Guid.Empty) throw new DomainException("Chưa chọn công ty cho tài khoản.");
        if (await companies.GetAsync(companyId) is null) throw new DomainException("Công ty không tồn tại.");
    }

    /// <summary>Mọi tài khoản đều phải có vai trò hợp lệ.</summary>
    private async Task EnsureRole(Guid roleId)
    {
        if (roleId == Guid.Empty) throw new DomainException("Chưa chọn vai trò cho tài khoản.");
        if (await roles.GetAsync(roleId) is null) throw new DomainException("Vai trò không tồn tại.");
    }

    private static void CheckPassword(string password)
    {
        if (password is null || password.Length < 6) throw new DomainException("Mật khẩu tối thiểu 6 ký tự.");
    }
}
