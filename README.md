# Check in tài xế

Web quản lý + app tài xế (PWA) trên ASP.NET Core 8.

## Chạy thử (cần .NET 8 SDK)

    cd src/CheckIn.Web
    dotnet run --urls http://0.0.0.0:5000

- Lần chạy đầu, cửa sổ console in ra tài khoản quản lý (`admin` + mật khẩu ngẫu nhiên). Hãy lưu lại.
- Máy tính: http://localhost:5000
- Điện thoại cùng Wi-Fi: http://<IP-máy-tính>:5000 (có thể phải mở cổng 5000 trên Windows Firewall)
- Vào "Tài xế" để tạo tài khoản, rồi "+ Thêm đơn" và chọn tài xế để giao.
- Dữ liệu và ảnh nằm trong `src/CheckIn.Web/App_Data` (nhớ sao lưu).

## Quy trình

| Trạng thái | Ai làm | Điều kiện sang bước sau |
|---|---|---|
| Chưa giao | Quản lý | Chọn tài xế |
| Chờ nhận | Tài xế | Nhận đơn (hoặc từ chối, đơn quay về Chưa giao) |
| Đã nhận | Tài xế | Chụp **bảng đón** để check in (mở trước giờ đón 120 phút) |
| Đã check in | Tài xế | Chụp **booking** khi đã đón khách |
| Hoàn thành | | |

Quản lý hủy được đơn chưa hoàn thành. Đổi giờ/điểm đón thì tài xế phải nhận lại.

## Công ty

Mọi tài khoản (quản lý lẫn tài xế) đều phải thuộc **một công ty**: mã công ty, tên, mã số thuế, địa chỉ.

- Quản lý công ty ở nút **Công ty** trong trang quản lý. Khi thêm tài xế, phải chọn công ty;
  đổi công ty của tài xế được ngay trong danh sách tài xế.
- Công ty còn tài khoản thì không xóa được (API trả 409), phải chuyển tài khoản sang công ty khác trước.
- Lần chạy đầu tạo sẵn công ty mặc định cho tài khoản quản lý (`Company.DefaultCode` trong `src/CheckIn.Domain/Company.cs`).
- Dữ liệu cũ (tài khoản tạo trước khi có bảng Company) tự động được gán vào công ty mặc định khi khởi động.
- Chuyển sang SQL Server: xem `database/schema.sql` (bảng `Companies`, cột `Users.CompanyId`).

## Trạng thái tài khoản

Mỗi tài khoản có một trạng thái, đổi trực tiếp ở danh sách tài xế:

| Trạng thái | Đăng nhập | Được giao / nhận đơn |
|---|---|---|
| **Đang hoạt động** | được | được |
| **Không hoạt động** | được (tạm ngưng) | không |
| **Đã bị chặn** | không | không |
| **Ra khỏi nhóm** | không | không |

- Chuyển sang *Đã bị chặn* / *Ra khỏi nhóm* thì phiên đăng nhập cũ đang mở mất hiệu lực ngay, không phải chờ cookie hết hạn.
- Tài xế *Không hoạt động* vẫn xem và hoàn thành được đơn đang có, chỉ không nhận đơn mới.
- Đổi trạng thái là `PUT /api/admin/drivers/{id}/status` với `{"status":"Active|Inactive|Blocked|Left"}`.
- Dữ liệu cũ dùng cờ boolean `Active` (`false` = khóa) được đổi thành *Đã bị chặn* khi khởi động.

## Vai trò và quyền

Vai trò nằm trong bảng, không hard-code trong code. Mỗi tài khoản có một vai trò, mỗi vai trò có **nhiều quyền**.

- Hai vai trò hệ thống được tạo sẵn: **Quản lý** (`ADMIN`, toàn quyền) và **Nhân viên** (`STAFF`: vào trang tài xế, nhận đơn, check in).
- Quản lý tại nút **Vai trò**: xem vai trò, tạo vai trò mới, tick/bỏ tick quyền cho từng vai trò.
- Danh mục quyền nằm trong `src/CheckIn.Domain/Permissions.cs` (mã quyền giống hệt trong `wwwroot/common.js`):

| Mã quyền | Ý nghĩa |
|---|---|
| `page.admin` | Vào trang quản lý |
| `page.driver` | Vào trang tài xế |
| `order.view.all` | Xem tất cả đơn |
| `order.create` / `order.edit` / `order.assign` / `order.cancel` | Tạo / sửa / giao / hủy đơn |
| `order.accept` | Nhận, từ chối đơn |
| `order.checkin` | Check in, hoàn thành |
| `staff.manage` | Quản lý tài khoản nhân viên |
| `company.manage` | Quản lý công ty |
| `role.view` / `role.manage` | Xem vai trò / tạo vai trò, gán quyền |

- Mỗi quyền là một policy của ASP.NET Core: API chỉ nhận request khi cookie đăng nhập có claim quyền tương ứng.
- Đổi quyền của một vai trò có hiệu lực **ngay** với cả phiên đang mở, không phải đợi đăng nhập lại.
- Vai trò **Quản lý** luôn giữ `page.admin`, `role.view`, `role.manage` — không gỡ được, nếu không sẽ tự khoá màn hình vai trò.
- Vai trò hệ thống không xoá được; vai trò khác chỉ xoá được khi không còn tài khoản nào dùng.

## Trạng thái đơn

Bảng `OrderStatuses` là danh mục trạng thái: Id, **Code** (mã nghiệp vụ), Name (tên hiển thị), Description, SortOrder.

| Mã | Tên mặc định |
|---|---|
| `New` | Chưa giao |
| `Assigned` | Chờ nhận |
| `Accepted` | Đã nhận |
| `CheckedIn` | Đã check in |
| `Completed` | Hoàn thành |
| `Cancelled` | Đã hủy |

- Dữ liệu đơn lưu **mã trạng thái** (`Orders.Status`), nên đổi tên hiển thị không phải sửa dữ liệu đơn cũ.
- Quản lý tại nút **Trạng thái** trong trang quản lý (quyền `order.status.manage`): đổi tên và mô tả.
- Danh mục chuẩn nằm trong `src/CheckIn.Domain/OrderStatus.cs`; ứng dụng tự tạo bảng lúc chạy lần đầu, trạng thái đã sửa tên thì giữ nguyên.
- **Mã trạng thái và quy trình chuyển trạng thái không đổi** — quy tắc vẫn nằm trong `src/CheckIn.Domain/Order.cs`.
- File JSON cũ lưu trạng thái dạng số vẫn đọc được, file mới lưu dạng chuỗi (`"Status":"Accepted"`).

## Loại đơn

Bảng `OrderTypes` là danh mục loại đơn: Id, **Code** (mã nghiệp vụ), Name, Description, SortOrder.

| Mã | Tên mặc định |
|---|---|
| `AirportPickup` | Đón sân bay |
| `AirportDropoff` | Trả sân bay |
| `City` | Nội thành |
| `RoundTrip` | Đi và về |

- Mỗi đơn **phải có loại** — thiếu loại thì API trả 400, loại không có trong danh mục cũng vậy.
- Quản lý tại nút **Loại đơn** trong trang quản lý (quyền `order.type.manage`): thêm, đổi tên, xoá.
- Loại đơn đang có đơn thì không xoá được (API trả 409).
- Danh mục chuẩn nằm trong `src/CheckIn.Domain/OrderType.cs`; ứng dụng tự tạo bảng lúc chạy lần đầu.
- Đơn cũ (tạo trước khi có loại đơn) hiện trống loại, sửa lại đơn thì phải chọn loại.

## Kiến trúc (phụ thuộc hướng vào trong)

    CheckIn.Web  ->  CheckIn.Infrastructure  ->  CheckIn.Application  ->  CheckIn.Domain

- **Domain**: đơn hàng, công ty và quy tắc chuyển trạng thái (`Order.cs`). Muốn đổi quy trình, sửa ở đây.
- **Application**: các thao tác nghiệp vụ và interface.
- **Infrastructure**: lưu JSON hoặc SQL Server, lưu ảnh, mã hóa mật khẩu.
- **Web**: API, đăng nhập, giao diện trong `wwwroot` (HTML/JS thuần, không cần npm).

## Chuyển sang SQL Server

1. Tạo database `CheckIn`, chạy `database/schema.sql`.
2. Trong `CheckIn.Infrastructure.csproj`, thêm `<UseSqlServer>true</UseSqlServer>` vào PropertyGroup đầu tiên (tải gói Microsoft.Data.SqlClient).
3. Trong `appsettings.json`: đặt `"Storage": "SqlServer"` và sửa `ConnectionStrings:Default`.

Dữ liệu đã nhập ở chế độ JSON không tự chuyển sang. Phần SQL Server **chưa được chạy thử**.

## Trước khi dùng thật

- Đưa lên máy chủ có **HTTPS**. HTTPS cần để lấy vị trí GPS và cài app đúng kiểu lên điện thoại, đồng thời bảo vệ mật khẩu.
  Cài app: Android Chrome > "Thêm vào màn hình chính"; iPhone Safari > Chia sẻ > "Thêm vào MH chính".
- Ảnh bảng đón/booking có thông tin khách: giới hạn người truy cập máy chủ và định kỳ xóa ảnh cũ.
- Nút chụp mở camera trên điện thoại, nhưng tài xế vẫn có thể chọn ảnh có sẵn tùy máy. Muốn chống gian lận chặt hơn thì cần camera trực tiếp trong app.
- Chưa có thông báo đẩy: danh sách tự làm mới mỗi 20 giây khi app đang mở.
