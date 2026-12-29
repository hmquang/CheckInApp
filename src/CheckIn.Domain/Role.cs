namespace CheckIn.Domain;

/// <summary>Vai trò của tài khoản. Một vai trò có nhiều quyền.</summary>
public sealed record Role(Guid Id, string Code, string Name, string Description);

/// <summary>Quyền hành động. Vai trò được gán nhiều quyền.</summary>
public sealed record Permission(Guid Id, string Code, string Name);
