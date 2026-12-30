# SmoothZoom

**Phóng to màn hình siêu mượt trên Windows 10/11 bằng cử chỉ chụm 2 ngón trên touchpad hoặc `Alt + cuộn chuột`, kèm giao diện Control Center hiện đại chuẩn Windows 11 và quản lý theo từng ứng dụng.**

[![Release](https://img.shields.io/github/v/release/HugoNguyenAn/SmoothZoom?style=flat-square&color=0078D4)](https://github.com/HugoNguyenAn/SmoothZoom/releases/latest)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg?style=flat-square)](LICENSE)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011%20(x64)-0078D4?style=flat-square)](#yêu-cầu-hệ-thống)
[![Miễn phí mãi mãi](https://img.shields.io/badge/Free%20Forever-Open%20Source-brightgreen?style=flat-square)](#miễn-phí-mãi-mãi)
[![100% Offline](https://img.shields.io/badge/100%25%20Offline-Zero%20Telemetry-5C2D91?style=flat-square)](#quyền-riêng-tư--bảo-mật)

[Tiếng Việt](README.vi.md) · [English](README.md) · [Tải bản mới nhất](https://github.com/HugoNguyenAn/SmoothZoom/releases/latest) · [Báo lỗi / Góp ý](https://github.com/HugoNguyenAn/SmoothZoom/issues/new)

---

## Miễn phí mãi mãi

SmoothZoom được xây dựng để trở thành công cụ hằng ngày gọn nhẹ, sạch sẽ cho người dùng Windows — **miễn phí mãi mãi và mã nguồn mở 100%**:

- **Miễn phí mãi mãi** — không dùng thử, không thuê bao, không khóa tính năng "Pro", không quảng cáo.
- **Mã nguồn mở (Giấy phép MIT)** — tự do xem code, kiểm tra an toàn, tùy biến hoặc tự build bất cứ lúc nào.
- **100% Offline** — không kết nối mạng, không thu thập dữ liệu (telemetry), không theo dõi, không cần tài khoản.
- **Nhẹ & tối ưu gốc Windows** — Control Center WPF hiện đại chuẩn Fluent kèm khay hệ thống chống mất icon; engine phóng to bằng Python thuần thư viện chuẩn (không cần cài thêm gói pip).

---

## Tính năng nổi bật

- **Pinch 2 ngón trên Touchpad & `Alt + cuộn chuột`**: Chụm 2 ngón trên Precision Touchpad để phóng to/thu nhỏ mượt mà ngay tại vị trí con trỏ, hoặc giữ `Alt` và cuộn chuột ở bất kỳ ứng dụng nào.
- **Kiểm soát theo từng ứng dụng (`apps.txt`)**: Chủ động chọn những app nhận cử chỉ pinch 2 ngón mà không cần giữ `Alt`. Hỗ trợ tìm kiếm ứng dụng đang mở, thêm tên `.exe` thủ công, hoặc dùng **công cụ chấm chọn cửa sổ trực tiếp trên màn hình**.
- **Đa chế độ phóng to linh hoạt**:
  - **Chế độ Zoom Thẳng (Straight Zoom)**: Đường phóng to thẳng mượt bám sát con trỏ chuột, không bị lệch hay ngoằn ngoèo.
  - **Zoom toàn Windows & Desktop (Global Zoom)**: Phóng to ở mọi nơi trên Windows thay vì chỉ trong danh sách app.
  - **Giữ nguyên Taskbar (`exclude_taskbar_mode`)**: Module độc lập thử nghiệm (`taskbar_exclude_zoom.py`, dùng `WC_MAGNIFIER`) giúp giữ thanh Taskbar ở kích thước 100% bình thường khi phóng to vùng làm việc.
- **Chuyển động mượt tùy biến sâu**:
  - **Bộ lọc One-Euro & DWM VSync**: Nội suy siêu mượt tới 120 FPS, tùy chỉnh độ nhạy pinch, độ mượt zoom/pan và vùng chống rung (deadzone).
  - **Rê theo mép màn hình (Edge Pan) & Con trỏ (Cursor Pan)**: Giữ khung hình đứng yên khi đang phóng to và trượt êm khi đưa chuột ra sát mép — chỉnh riêng tốc độ trục X/Y cùng vùng mép Trái, Phải, Trên/Dưới.
- **Control Center chuẩn Windows 11**:
  - Giao diện WPF hỗ trợ **Per-Monitor V2 DPI**, chuyển đổi **Sáng / Tối**, hiển thị % zoom trực tiếp theo thời gian thực.
  - 4 mục rõ ràng: **Tổng quan**, **Tốc độ & Vùng mép**, **Danh sách App**, và **Nâng cao & Hệ thống**.
  - Mọi thay đổi được lưu vào `config.ini` / `apps.txt` và áp dụng ngay lập tức.
- **Khay hệ thống (Tray) bền bỉ**:
  - Xem % zoom hiện tại, bật/tắt nhanh, chuyển chế độ, Reset về 100%, khởi động lại engine, thoát app.
  - Tự khôi phục icon khi `explorer.exe` khởi động lại.
  - Tùy chọn **Khởi động cùng Windows (Admin)** qua Task Scheduler để hoạt động ổn định cả với cửa sổ quyền Admin và không bị tắt khi rút sạc.

---

## Bắt đầu nhanh (Dành cho người dùng)

1. Vào mục [**Releases**](https://github.com/HugoNguyenAn/SmoothZoom/releases/latest) và tải tệp **`SmoothZoom-v2.1.0-Windows-x64.zip`**.
2. *(Tùy chọn)* Kiểm tra tính toàn vẹn bằng mã SHA-256 trong `SHA256SUMS.txt`:
   ```powershell
   Get-FileHash .\SmoothZoom-v2.1.0-Windows-x64.zip -Algorithm SHA256
   ```
3. **Giải nén toàn bộ** file ZIP ra một thư mục riêng (ví dụ `C:\Tools\SmoothZoom\`). Không chạy trực tiếp bên trong file ZIP.
4. Mở **`SmoothZoom.exe`** (hoặc `Start-SmoothZoom.bat`).
5. Tìm biểu tượng **SmoothZoom** ở khay hệ thống (nhấp đúp để mở **Control Center**).
6. Vào **Danh sách App** để chọn những ứng dụng bạn muốn dùng pinch 2 ngón không cần giữ `Alt`, sau đó thử chụm 2 ngón trên touchpad!

### Thao tác & Phím tắt

| Thao tác | Kết quả |
| --- | --- |
| **Chụm 2 ngón trên touchpad** | Phóng to / thu nhỏ mượt trong ứng dụng đã chọn (hoặc toàn Windows ở chế độ Global) |
| **`Alt` + Cuộn chuột** | Phóng to / thu nhỏ tại vị trí con trỏ chuột |
| **`Esc`** | Đưa mức zoom về lại 100% *(khi được bật)* |
| **`Alt + 0`** | Đưa mức zoom về lại 100% *(khi được bật)* |
| **`Ctrl + Alt + Z`** | Mở nhanh mục **Tốc độ & Vùng mép** |
| **Nhấp đúp icon ở khay** | Mở Control Center (không vô tình tắt SmoothZoom) |
| **Chuột phải icon ở khay** | Menu nhanh: trạng thái, bật/tắt, đổi chế độ, reset, khởi động lại engine, thoát |

---

## Các mục trong Control Center

| Mục | Chức năng chính |
| --- | --- |
| **Tổng quan** | Công tắc Bật/Tắt chính, % zoom trực tiếp, các chế độ Zoom Thẳng / Zoom toàn Windows / Không tính Taskbar / Rê theo chuột, phím tắt và Khởi động cùng Windows (Admin). |
| **Tốc độ & Vùng mép** | Mức zoom tối đa, độ nhạy pinch, độ mượt zoom/pan, tốc độ rê, tốc độ trượt mép X/Y và độ rộng vùng mép Trái / Phải / Trên-Dưới. |
| **Danh sách App** | Danh sách app đang mở có ô tìm kiếm, ô nhập tên `.exe` thủ công, và nút **chấm chọn cửa sổ trực tiếp trên màn hình** (`Esc` hoặc chuột phải để hủy). Tự lưu vào `apps.txt`. |
| **Nâng cao & Hệ thống** | Thao tác nhanh (reset zoom, mở tệp cấu hình, khởi động lại engine), chỉnh FPS render, thông số lọc One-Euro, ngưỡng tự tắt zoom và tinh chỉnh nhận diện pinch trên touchpad. |

---

## Tệp cấu hình & Cập nhật

SmoothZoom lưu toàn bộ thiết lập bằng văn bản thuần ngay cạnh `SmoothZoom.exe`:

- **`config.ini`** — Toàn bộ thông số zoom, touchpad, vùng mép, phím tắt và giao diện.
- **`apps.txt`** — Danh sách tên file `.exe` được bật pinch (mỗi dòng 1 app, không phân biệt hoa/thường), ví dụ:
  ```text
  antigravity.exe
  cursor.exe
  vscodium.exe
  ```

### Cách cập nhật lên bản mới

1. Chuột phải icon SmoothZoom ở khay hệ thống → chọn **Thoát SmoothZoom**.
2. Giải nén bản ZIP mới vào thư mục.
3. Nếu muốn giữ nguyên cài đặt cũ, sao chép `config.ini` và `apps.txt` từ thư mục cũ sang thư mục mới.

---

## Yêu cầu hệ thống

- **Hệ điều hành**: Windows 10 (64-bit) hoặc Windows 11 (64-bit)
- **Phần cứng**: Touchpad hỗ trợ Windows Precision (để dùng pinch 2 ngón) hoặc chuột bất kỳ (dùng `Alt` + cuộn)
- **Khi tự build từ mã nguồn**:
  - **Python 3.10+** (chỉ dùng thư viện chuẩn — **không cần `pip install` gì thêm**)
  - **.NET Framework 4.x** (có sẵn trên Windows 10/11) để biên dịch Control Center bằng `ui\build.ps1`
  - *(Tùy chọn)* **.NET 8 SDK** nếu muốn build thêm engine C# WinForms độc lập (`SmoothZoom.csproj`)

---

## Cấu trúc mã nguồn

```text
SmoothZoom/
├── ui/
│   ├── Program.cs              # Launcher đơn phiên bản & quản lý vòng đời
│   ├── MainWindow.cs           # Giao diện WPF Control Center chuẩn Windows 11
│   ├── TrayApp.cs              # Icon khay hệ thống chống mất & menu chuột phải
│   ├── EngineClient.cs         # Giao tiếp IPC nội bộ (127.0.0.1)
│   ├── SmoothZoomConfig.cs     # Đọc / ghi config.ini & apps.txt
│   ├── ModernTheme.cs          # Giao diện Sáng / Tối chuẩn Fluent
│   ├── SmoothZoom.ico/.png     # Bộ icon bật / tạm tắt
│   ├── app.manifest            # Hỗ trợ Per-Monitor V2 DPI
│   └── build.ps1               # Script build trực tiếp bằng csc.exe có sẵn trên Windows
├── smooth_zoom.py              # Engine phóng to chính, lọc One-Euro & xử lý touchpad
├── taskbar_exclude_zoom.py     # Module WC_MAGNIFIER độc lập (giữ nguyên Taskbar)
├── fluid_per_app.py            # Module hỗ trợ theo từng ứng dụng & cửa sổ
├── Start-SmoothZoom.bat        # Tệp mở nhanh SmoothZoom.exe
├── config.ini                  # Mẫu cấu hình mặc định
├── apps.txt                    # Mẫu danh sách app nhận pinch
├── SmoothZoom.csproj           # Project engine C# WinForms .NET 8 (tùy chọn)
├── Program.cs / ZoomEngine.cs / TouchpadReader.cs / NativeMethods.cs
├── LICENSE                     # Giấy phép mã nguồn mở MIT
└── SECURITY.md                 # Chính sách bảo mật & quyền riêng tư
```

---

## Tự build từ mã nguồn

Clone kho mã nguồn và build `SmoothZoom.exe` trực tiếp bằng trình biên dịch `csc.exe` có sẵn trên Windows (không cần cài Visual Studio):

```powershell
git clone https://github.com/HugoNguyenAn/SmoothZoom.git
cd SmoothZoom
.\ui\build.ps1
.\SmoothZoom.exe
```

*(Tùy chọn)* Build engine C# `.NET 8`:

```powershell
dotnet build SmoothZoom.csproj
```

Kiểm tra cú pháp Python:

```powershell
python -m py_compile smooth_zoom.py fluid_per_app.py taskbar_exclude_zoom.py
```

---

## Quyền riêng tư & Bảo mật

- **100% offline**: Không gửi dữ liệu ra internet, không telemetry, không tự động tải ngầm.
- **IPC chỉ chạy cục bộ**: Giao tiếp giữa Control Center và engine hoàn toàn qua địa chỉ loopback `127.0.0.1`.
- **Cấu hình rõ ràng, dễ kiểm soát**: Lưu toàn bộ trong `config.ini` và `apps.txt` ngay trên máy bạn.
- **Mã nguồn mở minh bạch**: Mọi dòng code đều công khai dưới giấy phép MIT. Xem chi tiết tại [SECURITY.md](SECURITY.md).

---

## Xử lý sự cố & Câu hỏi thường gặp

- **Pinch 2 ngón không ăn trong một ứng dụng?**
  Mở **Control Center → Danh sách App**, kiểm tra tên `.exe` của app đã được tick chưa (hoặc dùng nút chấm chọn cửa sổ), hoặc bật **Zoom toàn Windows**. Với các app chạy quyền Admin, hãy bật *Khởi động cùng Windows (Admin)* để SmoothZoom cũng chạy quyền tương ứng.
- **Chế độ giữ nguyên Taskbar (`exclude_taskbar_mode`) bị rung nhẹ?**
  Đây là module `WC_MAGNIFIER` thử nghiệm cô lập (`taskbar_exclude_zoom.py`), không ảnh hưởng tới chế độ mặc định. Bạn có thể tắt bất cứ lúc nào trong **Tổng quan** hoặc menu khay để quay về chế độ mặc định ổn định nhất.
- **Gỡ cài đặt thế nào?**
  Thoát SmoothZoom ở khay hệ thống, tắt tùy chọn *Khởi động cùng Windows* (hoặc xóa tác vụ `SmoothZoom_AdminStartup` trong Task Scheduler), sau đó xóa thư mục là xong sạch sẽ.
- **Gặp lỗi hoặc muốn đề xuất tính năng?**
  [Tạo issue mới](https://github.com/HugoNguyenAn/SmoothZoom/issues/new) kèm phiên bản Windows, mẫu touchpad, ứng dụng gặp lỗi và các bước tái hiện.

---

## Lộ trình tiếp theo

Các cải tiến dự kiến cho phiên bản sắp tới:
- Giảm rung cho module cô lập `exclude_taskbar_mode` (`taskbar_exclude_zoom.py`).
- Tự động ghi nhớ trạng thái Bật/Tắt lần cuối, giao diện Sáng/Tối, ngôn ngữ, tab đang mở và vị trí cửa sổ.
- Nút chuyển đổi ngôn ngữ **VI / EN** tức thì ngay trên thanh tiêu đề Control Center và menu khay hệ thống.

---

## Giấy phép

**SmoothZoom miễn phí mãi mãi và mã nguồn mở theo [Giấy phép MIT](LICENSE).**

Copyright © 2026 [HugoNguyenAn](https://github.com/HugoNguyenAn) — Các bản phát hành chính thức được đăng tải tại [GitHub Releases](https://github.com/HugoNguyenAn/SmoothZoom/releases).
