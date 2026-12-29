namespace CheckIn.Domain;

/// <summary>
/// Công ty mà tài khoản thuộc về. Mọi tài khoản (quản lý lẫn tài xế) đều phải gắn với một công ty.
/// </summary>
public sealed record Company(Guid Id, string Code, string Name, string Mst, string Address)
{
    /// <summary>Công ty mặc định: nơi xử lý tài khoản tạo trước khi có bảng Company.</summary>
    public const string DefaultCode = "KNCompany";
    public const string DefaultName = "Công ty TNHH Du lịch & Thương mại Khánh Nguyên";

    /// <summary>Mã công ty luôn viết hoa để không trùng nhau giữa JSON và SQL Server.</summary>
    public static string NormalizeCode(string code) => code.Trim().ToUpperInvariant();
}
