using CheckIn.Domain;

namespace CheckIn.Application;

public sealed class AccountService(IUserRepository users, IPasswordService passwords)
{
    public async Task<User?> LoginAsync(string phone, string password)
    {
        var user = await users.FindByPhoneAsync(phone.Trim());
        return user is { Active: true } && passwords.Verify(user.PasswordHash, password) ? user : null;
    }

    public Task<IReadOnlyList<User>> ListAsync() => users.ListAsync();

    public async Task<User> CreateAsync(string name, string phone, string password, Role role)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(phone))
            throw new DomainException("Thiếu tên hoặc số điện thoại.");
        CheckPassword(password);
        if (await users.FindByPhoneAsync(phone.Trim()) is not null)
            throw new DomainException("Số điện thoại đã có tài khoản.");
        var user = new User(Guid.NewGuid(), name.Trim(), phone.Trim(), passwords.Hash(password), role, true);
        await users.SaveAsync(user);
        return user;
    }

    public async Task SetActiveAsync(Guid id, bool active)
    {
        var user = await Driver(id);
        await users.SaveAsync(user with { Active = active });
    }

    public async Task ResetPasswordAsync(Guid id, string password)
    {
        CheckPassword(password);
        var user = await Driver(id);
        await users.SaveAsync(user with { PasswordHash = passwords.Hash(password) });
    }

    private async Task<User> Driver(Guid id) =>
        await users.GetAsync(id) is { Role: Role.Driver } u ? u : throw new NotFoundException("Không tìm thấy tài xế.");

    private static void CheckPassword(string password)
    {
        if (password is null || password.Length < 6) throw new DomainException("Mật khẩu tối thiểu 6 ký tự.");
    }
}
