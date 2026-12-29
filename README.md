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

## Kiến trúc (phụ thuộc hướng vào trong)

    CheckIn.Web  ->  CheckIn.Infrastructure  ->  CheckIn.Application  ->  CheckIn.Domain

- **Domain**: đơn hàng và quy tắc chuyển trạng thái (`Order.cs`). Muốn đổi quy trình, sửa ở đây.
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
