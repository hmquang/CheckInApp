namespace CheckIn.Domain;

/// <summary>
/// Tài khoản. Luôn thuộc một công ty (CompanyId bắt buộc), có một vai trò (RoleId)
/// và một trạng thái (Status).
/// </summary>
public sealed record User(
    Guid Id, string Name, string Phone, string PasswordHash,
    Guid RoleId, AccountStatus Status, Guid CompanyId);
