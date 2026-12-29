namespace CheckIn.Domain;

/// <summary>Danh mục quyền của hệ thống.</summary>
public static class Permissions
{
    public const string PageAdmin = "page.admin";      // Vào trang quản lý
    public const string PageDriver = "page.driver";    // Vào trang tài xế
    public const string OrderViewAll = "order.view.all";// Xem tất cả đơn
    public const string OrderCreate = "order.create";  // Tạo đơn
    public const string OrderEdit = "order.edit";      // Sửa đơn
    public const string OrderAssign = "order.assign";  // Giao đơn cho tài xế
    public const string OrderCancel = "order.cancel";  // Hủy đơn
    public const string OrderAccept = "order.accept";  // Nhận / từ chối đơn
    public const string OrderCheckIn = "order.checkin";// Check in / hoàn thành
    public const string StaffManage = "staff.manage";  // Quản lý tài khoản nhân viên
    public const string CompanyManage = "company.manage"; // Quản lý công ty
    public const string OrderStatusManage = "order.status.manage"; // Sửa tên trạng thái đơn
    public const string OrderTypeManage = "order.type.manage"; // Quản lý loại đơn
    public const string RoleView = "role.view";        // Xem vai trò và quyền
    public const string RoleManage = "role.manage";    // Tạo vai trò, gán quyền

    /// <summary>Danh mục đầy đủ: mã quyền và tên hiển thị.</summary>
    public static readonly IReadOnlyList<(string Code, string Name)> Catalog =
    [
        (PageAdmin, "Vào trang quản lý"),
        (PageDriver, "Vào trang tài xế"),
        (OrderViewAll, "Xem tất cả đơn"),
        (OrderCreate, "Tạo đơn"),
        (OrderEdit, "Sửa đơn"),
        (OrderAssign, "Giao đơn cho tài xế"),
        (OrderCancel, "Hủy đơn"),
        (OrderAccept, "Nhận / từ chối đơn"),
        (OrderCheckIn, "Check in / hoàn thành"),
        (StaffManage, "Quản lý tài khoản nhân viên"),
        (CompanyManage, "Quản lý công ty"),
        (OrderStatusManage, "Sửa tên trạng thái đơn"),
        (OrderTypeManage, "Quản lý loại đơn"),
        (RoleView, "Xem vai trò và quyền"),
        (RoleManage, "Tạo vai trò, gán quyền")
    ];
}

/// <summary>Mã vai trò hệ thống.</summary>
public static class RoleCodes
{
    public const string Admin = "ADMIN";   // Quản lý
    public const string Staff = "STAFF";   // Nhân viên
}

/// <summary>
/// Id cố định của vai trò hệ thống. Cần cố định để dữ liệu cũ (đang lưu tên vai trò)
/// ánh xạ sang Id khi nâng cấp, không phụ thuộc thứ tự khởi tạo.
/// </summary>
public static class SystemRoles
{
    public static readonly Guid AdminId = new("0192f1a0-0000-4000-8000-000000000001");
    public static readonly Guid StaffId = new("0192f1a0-0000-4000-8000-000000000002");
}

/// <summary>Quyền mặc định của từng vai trò hệ thống, dùng lúc tạo vai trò mới.</summary>
public static class DefaultRolePermissions
{
    public static readonly IReadOnlyList<string> Admin =
    [
        Permissions.PageAdmin, Permissions.PageDriver, Permissions.OrderViewAll, Permissions.OrderCreate,
        Permissions.OrderEdit, Permissions.OrderAssign, Permissions.OrderCancel, Permissions.OrderAccept,
        Permissions.OrderCheckIn, Permissions.StaffManage, Permissions.CompanyManage, Permissions.OrderStatusManage,
        Permissions.OrderTypeManage, Permissions.RoleView, Permissions.RoleManage
    ];

    public static readonly IReadOnlyList<string> Staff =
    [
        Permissions.PageDriver, Permissions.OrderAccept, Permissions.OrderCheckIn
    ];
}
