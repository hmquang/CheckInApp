namespace CheckIn.Domain;

/// <summary>Trạng thái tài khoản.</summary>
public enum AccountStatus
{
    /// <summary>Đang hoạt động: dùng đầy đủ, được giao và nhận đơn.</summary>
    Active,
    /// <summary>Không hoạt động: tạm ngưng, vẫn đăng nhập được nhưng không nhận đơn mới.</summary>
    Inactive,
    /// <summary>Đã bị chặn: không đăng nhập được.</summary>
    Blocked,
    /// <summary>Ra khỏi nhóm: không còn thuộc nhóm, không đăng nhập được.</summary>
    Left
}

public static class AccountStatusRules
{
    /// <summary>Trạng thái được phép đăng nhập.</summary>
    public static bool CanLogin(this AccountStatus status) =>
        status is AccountStatus.Active or AccountStatus.Inactive;

    /// <summary>Trạng thái được giao đơn và nhận đơn.</summary>
    public static bool CanTakeOrder(this AccountStatus status) =>
        status == AccountStatus.Active;
}
