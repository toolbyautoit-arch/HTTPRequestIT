# HTTP Tool Kit (HTTPRequestIT)

[![Platform](https://img.shields.io/badge/Platform-Windows_10%2B-blue.svg?style=flat-square&logo=windows)](https://microsoft.com)
[![Framework](https://img.shields.io/badge/Framework-.NET_10_WPF-purple.svg?style=flat-square&logo=dotnet)](https://dotnet.microsoft.com)
[![License](https://img.shields.io/badge/License-MIT-green.svg?style=flat-square)](LICENSE)

[🇻🇳 Tiếng Việt](#tiếng-việt) | [🇬🇧 English](#english)

---

<a name="tiếng-việt"></a>
## 🇻🇳 Tiếng Việt

**HTTP Tool Kit (HTTPRequestIT)** là giải pháp toàn diện cho Windows nhằm kiểm tra, bắt gói tin HTTP/HTTPS, can thiệp proxy, soạn thảo & gửi lại API (Postman-style), giả lập phản hồi (Mock Rules), và gỡ lỗi chuyên sâu Riot League Client (LCU).

Ứng dụng được xây dựng trên nền tảng **C# WPF (.NET 10)** kết hợp **Microsoft Edge WebView2** cho giao diện hiện đại và thư viện lõi **Titanium.Web.Proxy**.

---

### ✨ Tính Năng Nổi Bật

1. **Bắt gói tin HTTP/HTTPS Toàn Hệ Thống (System-Proxy Capture)**:
   - Tự động cấu hình Windows System Proxy (cổng `8888`) và giải mã SSL/TLS với chứng chỉ Root CA tự ký.
   - Hỗ trợ lọc gói tin theo **Process ID (PID)** hoặc **Tên tiến trình** (hỗ trợ cả ứng dụng 32-bit và 64-bit).
   - Xem chi tiết Headers, Query Parameters, Request Body, Response Body (hỗ trợ định dạng & tô màu cú pháp JSON).

2. **Chế Độ Kết Nối Trực Tiếp League Client (LCU Direct Mode)**:
   - Giao tiếp trực tiếp với League Client qua tệp `lockfile` (`FileShare.ReadWrite`), giải mã cơ chế xác thực HTTPS Basic và chứng chỉ tự ký của Riot.
   - Bỏ qua cơ chế cách ly proxy của CEF, chứng chỉ pinning và QUIC — xem được 100% dữ liệu mà system proxy thông thường không bắt được.
   - Bắt luồng sự kiện thời gian thực (Live WebSocket Event Stream) từ LCU qua giao diện và dòng lệnh.

3. **API Composer (Kiểu Postman)**:
   - Soạn thảo và gửi các HTTP request tùy biến (hỗ trợ đầy đủ `GET`, `POST`, `PUT`, `DELETE`, `PATCH`, `HEAD`, `OPTIONS`).
   - Hỗ trợ route đặc biệt `lcu:/path` để gọi thẳng vào League Client đang chạy trên máy.
   - Sao chép nhanh request thành cURL, URL hoặc JSON Body.

4. **Bộ Giả Lập Phản Hồi (Mock Rules Engine)**:
   - Đặt quy tắc khớp URL theo chuỗi hoặc Regex để can thiệp luồng dữ liệu.
   - Tùy chỉnh mã trạng thái HTTP (200, 404, 500,...), custom Headers, nội dung JSON Body và tạo độ trễ nhân tạo (Delay ms).

5. **CLI Headless Dành Cho AI Agent & Tự Động Hóa**:
   - Sử dụng chung engine LCU mà không cần mở giao diện GUI và **hoàn toàn không can thiệp vào Proxy của Windows**.
   - Trả lời bằng định dạng JSON chuẩn cho các công cụ tự động hóa hoặc AI Agent (Claude, Gemini, Antigravity,...).

6. **An Toàn Mạng & Khôi Phục Proxy (Network Safety)**:
   - Tự động dọn dẹp proxy khi đóng ứng dụng hoặc khi gặp sự cố đột ngột.
   - Nút **Khôi phục mạng / Reset Proxy** tích hợp trong tab SSL Cert cùng tệp batch `Khoi-Phuc-Mang-HTTPRequestIT.bat` để đảm bảo kết nối mạng của máy luôn an toàn.

---

### 💻 Hướng Dẫn Sử Dụng CLI (Headless Mode)

Tất cả các lệnh CLI trả về JSON chuẩn, không hiển thị cửa sổ và không chỉnh sửa proxy hệ thống:

```powershell
# Kiểm tra trạng thái kết nối tới League Client (port, lockfile, PID)
HTTPRequestIT.exe --lcu-status

# Truy vấn thông tin tài khoản đang đăng nhập
HTTPRequestIT.exe --lcu-get /lol-summoner/v1/current-summoner

# Gọi bất kỳ endpoint REST nào của LCU với method tùy chọn
HTTPRequestIT.exe --lcu-call GET /lol-gameflow/v1/session

# Thực hiện truy vấn hàng loạt (tối đa 20 endpoints cùng lúc)
HTTPRequestIT.exe --lcu-all GET /lol-summoner/v1/current-summoner /lol-gameflow/v1/session

# Tra cứu các sự kiện WebSocket theo từ khóa
HTTPRequestIT.exe --lcu-events --filter champ-select

# Lắng nghe luồng sự kiện WebSocket trực tiếp (mặc định 30 giây, JSON lines)
HTTPRequestIT.exe --lcu-stream --seconds 30 --filter champ-select

# Lắng nghe toàn bộ sự kiện trong 60 giây và lưu vào file
HTTPRequestIT.exe --lcu-stream --seconds 60 > events.jsonl

# Xem hướng dẫn chi tiết
HTTPRequestIT.exe --help
```

---

### 🛠️ Cài Đặt & Biên Dịch (Build)

#### Yêu Cầu Hệ Thống:
- Windows 10 hoặc Windows 11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/)
- [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/en-us/microsoft-edge/webview2/) (thường đã có sẵn trên Windows 10/11)
- Visual Studio 2022 (v17.10 trở lên) hoặc Visual Studio 2026 với workload *.NET Desktop Development*

#### Mở Bằng Visual Studio:
Dự án hỗ trợ cả định dạng Solution mới (`.slnx`) lẫn truyền thống (`.sln`):
- Mở `HttpToolKit.slnx` hoặc `HttpToolKit.sln` trực tiếp trong Visual Studio.
- Nhấn `F5` hoặc chọn cấu hình **Debug / Release** rồi bấm **Build Solution**.

#### Biên Dịch Bằng .NET CLI:
```powershell
# Tải mã nguồn
git clone https://github.com/toolbyautoit-arch/HTTPRequestIT.git
cd HTTPRequestIT

# Khôi phục dependencies
dotnet restore HttpToolKit.slnx

# Biên dịch bản Release
dotnet build HttpToolKit.slnx -c Release

# Xuất bản (Publish self-contained hoặc framework-dependent)
dotnet publish HTTPRequestIT.csproj -c Release -r win-x64 --self-contained false -o ./publish
```

File thực thi và tài nguyên sẽ nằm tại: `bin/Release/net10.0-windows/`.

### 📄 Giấy phép

Mã nguồn phát hành theo giấy phép [MIT](LICENSE).

---

<a name="english"></a>
## 🇬🇧 English

**HTTP Tool Kit (HTTPRequestIT)** is a high-performance Windows HTTP/HTTPS traffic inspector, proxy interceptor, Postman-style API composer, mock server, and League Client (LCU) debugger. 

Built with **C# WPF (.NET 10)**, **Microsoft Edge WebView2** for a responsive dark UI, and powered by **Titanium.Web.Proxy**.

---

### ✨ Core Features

1. **System-Proxy Traffic Capture**:
   - Intercepts system-wide HTTP/HTTPS traffic on local port `8888` with SSL/TLS decryption via a custom Root CA certificate.
   - Filter traffic by **Process ID (PID)** or **Process Name** (supports both 32-bit and 64-bit applications).
   - Rich payload inspector: Headers, Query Parameters, Form Data, Request/Response Bodies with JSON formatting and syntax highlighting.

2. **LCU Direct Mode (Riot League of Legends Client)**:
   - Direct integration via the client's `lockfile` (`FileShare.ReadWrite`), bypassing CEF proxy bypass isolation and certificate pinning.
   - Seamless interaction with local LCU REST APIs and WebSocket streams.
   - Live stream event capture for champ select, lobby, gameflow, TFT, and summoner data.

3. **API Composer & Replay**:
   - Postman-like interface to craft, modify, and replay custom HTTP/HTTPS requests (`GET`, `POST`, `PUT`, `DELETE`, `PATCH`, `HEAD`, `OPTIONS`).
   - Special `lcu:/path` scheme to send authenticated calls directly to the local League Client.
   - Quick export actions: Copy as cURL, Copy URL, Copy Body.

4. **Mock Rules Engine**:
   - Match requests using substring or Regular Expressions.
   - Return simulated status codes (e.g. 200, 400, 500), customized headers, mock JSON responses, and artificial delay.

5. **Headless CLI for AI Agents & CI/CD**:
   - Invoke the exact same LCU engine directly from the command line without opening a GUI window.
   - **Never alters Windows system proxy**, safe for automated agents (Claude Code, Gemini, Antigravity) and background scripts.
   - Output structured JSON envelopes to `stdout`.

6. **Network Safety & Fail-safe Recovery**:
   - Automatic proxy detachment on application shutdown or crash.
   - Integrated **Khôi phục mạng / Reset Proxy** button and dedicated emergency batch script `Khoi-Phuc-Mang-HTTPRequestIT.bat`.

---

### 💻 CLI Reference (Headless Mode)

All CLI commands output machine-readable JSON:

```powershell
# Check LCU connection status
HTTPRequestIT.exe --lcu-status

# Query current logged-in summoner
HTTPRequestIT.exe --lcu-get /lol-summoner/v1/current-summoner

# Execute any REST method on LCU
HTTPRequestIT.exe --lcu-call GET /lol-gameflow/v1/session

# Batch query up to 20 endpoints in one call
HTTPRequestIT.exe --lcu-all GET /lol-summoner/v1/current-summoner /lol-gameflow/v1/session

# Search available WebSocket event names
HTTPRequestIT.exe --lcu-events --filter champ-select

# Stream live WebSocket events for 30 seconds
HTTPRequestIT.exe --lcu-stream --seconds 30 --filter champ-select

# Save 60 seconds of live events to JSONL file
HTTPRequestIT.exe --lcu-stream --seconds 60 > events.jsonl

# Display CLI help
HTTPRequestIT.exe --help
```

---

### 🛠️ Building & Running

#### Prerequisites:
- Windows 10 / Windows 11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/)
- [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/en-us/microsoft-edge/webview2/)
- Visual Studio 2022 (v17.10+) or Visual Studio 2026 (.NET Desktop Workload)

#### Using Visual Studio:
- Open `HttpToolKit.slnx` (or `HttpToolKit.sln`).
- Select configuration **Debug** or **Release** and press `Ctrl + Shift + B` (or `F5` to debug).

#### Using .NET CLI:
```powershell
# Clone the source
git clone https://github.com/toolbyautoit-arch/HTTPRequestIT.git
cd HTTPRequestIT

# Restore dependencies
dotnet restore HttpToolKit.slnx

# Build Release binary
dotnet build HttpToolKit.slnx -c Release

# Publish standalone folder
dotnet publish HTTPRequestIT.csproj -c Release -r win-x64 --self-contained false -o ./publish
```

The compiled binary and assets will be generated in `bin/Release/net10.0-windows/`.

---

### 📁 Architecture Overview

```
HttpToolKit / HTTPRequestIT/
├── HttpToolKit.slnx             # Solution XML definition (.slnx)
├── HttpToolKit.sln              # Classic Solution definition (.sln)
├── HTTPRequestIT.csproj         # Project configuration & NuGet dependencies
├── MainWindow.xaml / .cs        # WPF window & WebView2 bi-directional bridge
├── LcuCli.cs                    # Headless CLI entrypoint for AI Agents
├── Models/
│   ├── CapturedRequest.cs       # Captured traffic model
│   ├── MockRule.cs              # Mocking rule model
│   ├── ProcessItem.cs           # Target process info (PID, architecture)
│   └── ReplayRequest.cs         # Composer request model
├── Services/
│   ├── ProxyService.cs          # Titanium proxy server & SSL interceptor
│   ├── LcuService.cs            # League Client lockfile, REST & WebSocket client
│   ├── MockRuleManager.cs       # Mock rule evaluation engine
│   ├── ProcessService.cs        # Windows process enumerator
│   ├── ReplayService.cs         # Postman HTTP dispatcher
│   └── SystemProxyManager.cs    # Windows WinINet / registry proxy manager
└── WebUI/
    ├── index.html               # Single Page Application
    ├── style.css                # Postman/HTTP Toolkit dark theme
    └── app.js                   # Client-side UI logic & bridge handler
```

---

### 📄 License

This project is licensed under the [MIT License](LICENSE).
