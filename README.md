# HTTPRequestIT

[![Platform](https://img.shields.io/badge/Platform-Windows_10%2B-blue.svg?style=flat-square&logo=windows)](https://microsoft.com)
[![Framework](https://img.shields.io/badge/Framework-.NET_10_WPF-purple.svg?style=flat-square&logo=dotnet)](https://dotnet.microsoft.com)
[![License](https://img.shields.io/badge/License-MIT-green.svg?style=flat-square)](LICENSE)

[Tiếng Việt](#-tiếng-việt) • [English](#-english)

---

## 🇻🇳 Tiếng Việt

### 📖 Giới thiệu tổng quan
**HTTPRequestIT** là ứng dụng kiểm tra và can thiệp lưu lượng mạng HTTP/HTTPS hiệu năng cao trên Windows, tích hợp bộ soạn thảo API (API Composer) và công cụ gỡ lỗi League Client (LCU). Được phát triển bằng công nghệ C# WPF (.NET 10), Microsoft WebView2 và thư viện Titanium.Web.Proxy.

---

### ✨ Tính năng nổi bật
- **Bắt gói tin qua System Proxy**: Ghi nhận toàn bộ lưu lượng HTTP/HTTPS từ trình duyệt web và các phần mềm desktop thông qua local Titanium proxy (cổng 8888). Có bộ lọc theo Process Name và PID.
- **LCU Direct Mode**: Giao tiếp trực tiếp với REST API và WebSocket của League Client (LCU) thông qua cơ chế xác thực lockfile (vượt qua cơ chế cô lập proxy CEF và cert pinning).
- **Bộ soạn thảo API (Postman-style Composer)**: Tự do tạo và phát lại (replay) các HTTP request với method, headers và body payload tùy biến.
- **Cơ chế Mock Rule Engine**: Tự động đánh chặn các request khớp với mẫu URL định trước và trả về status code, header, body giả lập hoặc chèn độ trễ mạng nhân tạo.
- **Headless CLI cho AI Agent**: Chạy tự động kiểm tra LCU từ dòng lệnh không cần khởi chạy giao diện GUI, trả về kết quả định dạng JSON chuẩn.
- **Giao diện Dark Theme hiện đại**: Xây dựng trên nền tảng WebView2 mượt mà, phản hồi nhanh chóng.

---

### 💻 Hướng dẫn dòng lệnh (Headless Agent Mode)
File `HTTPRequestIT.exe` có thể được gọi trực tiếp từ terminal mà không cần bật GUI hoặc đổi cài đặt proxy Windows:

```powershell
# Kiểm tra trạng thái kết nối tới LCU
HTTPRequestIT.exe --lcu-status

# Truy vấn endpoint LCU (ví dụ: thông tin summoner hiện tại)
HTTPRequestIT.exe --lcu-get /lol-summoner/v1/current-summoner

# Gọi phương thức REST bất kỳ trên LCU
HTTPRequestIT.exe --lcu-call GET /lol-gameflow/v1/session

# Truy vấn nhiều endpoint cùng lúc dạng batch
HTTPRequestIT.exe --lcu-all GET /lol-summoner/v1/current-summoner /lol-gameflow/v1/session

# Liệt kê các sự kiện WebSocket của LCU
HTTPRequestIT.exe --lcu-events --filter champ-select

# Stream trực tiếp sự kiện WebSocket LCU dưới dạng JSON lines
HTTPRequestIT.exe --lcu-stream --seconds 30 --filter champ-select
```

---

### 🚀 Hướng dẫn Biên dịch & Chạy

#### Yêu cầu hệ thống
- Windows 10/11 (64-bit)
- .NET 10 SDK
- Microsoft Edge WebView2 Runtime

#### Biên dịch từ mã nguồn
```powershell
git clone https://github.com/toolbyautoit-arch/HTTPRequestIT.git
cd HTTPRequestIT
dotnet build -c Release
```
File thực thi và tài nguyên sẽ nằm tại: `bin/Release/net10.0-windows/`.

---

### 📄 Giấy phép
Mã nguồn phát hành theo giấy phép [MIT](LICENSE).

---

## 🇬🇧 English

### 📖 Overview
**HTTPRequestIT** is a high-performance Windows HTTP/HTTPS traffic inspector, proxy interceptor, API composer, and League Client (LCU) debugger built with C# WPF (.NET 10), Microsoft WebView2, and Titanium.Web.Proxy.

---

### ✨ Key Features
- **System-Proxy Traffic Capture**: Captures HTTP/HTTPS traffic from browsers and desktop applications via local Titanium proxy (port 8888). Filterable by Process Name and PID.
- **LCU Direct Mode**: Intercepts and interacts with local League Client (LCU) REST and WebSocket APIs directly via lockfile authentication (bypassing CEF proxy isolation and cert pinning).
- **Postman-style API Composer**: Craft and replay HTTP requests with customized methods, headers, and payloads.
- **Mock Rule Engine**: Intercept requests matching URL patterns and return simulated status codes, custom response headers, bodies, or artificial delay.
- **Headless CLI for Agents**: Run automated LCU inspections and queries without UI overhead, outputting machine-readable JSON.
- **Modern Dark UI**: Powered by WebView2 for a sleek, responsive interface.

---

### 💻 CLI Usage (Headless Agent Mode)
`HTTPRequestIT.exe` can be invoked from the command line without launching the GUI or modifying Windows proxy settings:

```powershell
# Check LCU connection status
HTTPRequestIT.exe --lcu-status

# Query LCU endpoint (e.g., current summoner)
HTTPRequestIT.exe --lcu-get /lol-summoner/v1/current-summoner

# Call any REST method on LCU
HTTPRequestIT.exe --lcu-call GET /lol-gameflow/v1/session

# Query multiple endpoints in batch
HTTPRequestIT.exe --lcu-all GET /lol-summoner/v1/current-summoner /lol-gameflow/v1/session

# List LCU websocket events
HTTPRequestIT.exe --lcu-events --filter champ-select

# Stream live LCU websocket events as JSON lines
HTTPRequestIT.exe --lcu-stream --seconds 30 --filter champ-select
```

---

### 🚀 Build & Run

#### Prerequisites
- Windows 10/11
- .NET 10 SDK
- Microsoft Edge WebView2 Runtime

#### Build from source
```powershell
git clone https://github.com/toolbyautoit-arch/HTTPRequestIT.git
cd HTTPRequestIT
dotnet build -c Release
```
The compiled binary and assets will be generated in `bin/Release/net10.0-windows/`.

---

### 📄 License
MIT
