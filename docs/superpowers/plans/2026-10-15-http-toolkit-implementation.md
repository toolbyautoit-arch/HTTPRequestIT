# HTTP Debugger & API Interceptor Tool (HTTPRequestIT - formerly HttpToolKit) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

## Overview
Xây dựng ứng dụng **HTTPRequestIT** bằng C# WPF (.NET 10) với giao diện Web local độc lập (Microsoft.Web.WebView2) và lõi proxy `Titanium.Web.Proxy`. Ứng dụng cung cấp cho QA/Tester công cụ bắt request, kiểm tra kết nối API của các ứng dụng Windows (cả 32-bit và 64-bit), hỗ trợ lọc tất cả ứng dụng hoặc một ứng dụng cụ thể, đi kèm bộ công cụ **Postman-style Composer** (sửa và gửi lại request) và **Mock Rule Engine** (giả lập phản hồi, mã lỗi, delay).

---

## File Structure & Responsibilities

```
HTTPRequestIT/
├── HTTPRequestIT.csproj                   # Project config, NuGet references, WebUI content copy
├── MainWindow.xaml                      # WPF Window containing WebView2 control
├── MainWindow.xaml.cs                   # Bridge between WebView2 messages and C# Services
├── Models/
│   ├── CapturedRequest.cs               # Data model for captured HTTP/HTTPS request and response
│   ├── ProcessItem.cs                   # Process info (PID, ProcessName, Title, Architecture)
│   ├── MockRule.cs                      # Mocking rule model (URL matcher, status, headers, body, delay)
│   └── ReplayRequest.cs                 # Composer request/response model
├── Services/
│   ├── ProxyService.cs                  # Titanium.Web.Proxy engine, PID resolver, interceptor, cert manager
│   ├── ProcessService.cs                # Enumerate active 32-bit & 64-bit Windows processes
│   ├── MockRuleManager.cs               # Matcher and mock response executor
│   └── ReplayService.cs                 # Postman-style HTTP client executor (send/replay requests)
└── WebUI/
    ├── index.html                       # Single-page UI structure
    ├── style.css                        # Modern dark-mode styling (Postman/HTTP Toolkit palette)
    └── app.js                           # UI logic, state management, WebView2 message handler
```

---

## Tasks

### Task 1: Update Project Configuration & Models
- [ ] Configure `HTTPRequestIT.csproj` with WebUI content item group to preserve directory structure on build.
- [ ] Create `Models/CapturedRequest.cs` (ID, Timestamp, Method, Url, Host, Path, StatusCode, ProcessId, ProcessName, RequestHeaders, RequestBody, ResponseHeaders, ResponseBody, DurationMs).
- [ ] Create `Models/ProcessItem.cs` (Id, Name, Title, ExePath, Is64Bit).
- [ ] Create `Models/MockRule.cs` (Id, Name, IsEnabled, UrlPattern, Method, StatusCode, DelayMs, ResponseHeaders, ResponseBody).
- [ ] Create `Models/ReplayRequest.cs` (Method, Url, Headers, Body, Auth).

### Task 2: Implement Core Services in C#
- [ ] Implement `Services/ProcessService.cs`:
  - List running processes with window titles or valid names.
  - Detect architecture (32-bit vs 64-bit) safely.
- [ ] Implement `Services/MockRuleManager.cs`:
  - In-memory collection of mock rules, CRUD operations.
  - Matching logic (URL wildcard/regex, Method check).
- [ ] Implement `Services/ReplayService.cs`:
  - Execute custom HTTP requests via `HttpClient` and return status, duration, headers, and body.
- [ ] Implement `Services/ProxyService.cs`:
  - Initialize `ProxyServer` with transparent/system proxy endpoint.
  - Handle Certificate installation / trust via Titanium's CertificateManager.
  - Implement PID resolution via `e.HttpClient.ProcessId.Value`.
  - Process filtering: check if request matches target PID/process name.
  - Integrate `MockRuleManager`: return mock response if matched.
  - Capture request & response payloads without blocking app throughput.

### Task 3: Implement WPF & WebView2 Bridge in MainWindow
- [ ] Update `MainWindow.xaml` to contain a full-screen `wv2:WebView2` control and proper window attributes (title, icon, min size).
- [ ] In `MainWindow.xaml.cs`:
  - Initialize WebView2 (`EnsureCoreWebView2Async`).
  - Set up navigation to local `WebUI/index.html`.
  - Register message dispatcher (`WebMessageReceived`) handling commands:
    - `startCapture`, `stopCapture`, `clearCapture`
    - `getProcesses`, `setTargetProcess`
    - `getMockRules`, `saveMockRule`, `deleteMockRule`, `toggleMockRule`
    - `sendReplayRequest`
    - `trustCertificate`, `getCertificateStatus`
  - Push captured requests, process updates, and certificate status to WebView2 via `PostWebMessageAsJson`.
  - Ensure graceful shutdown (clean up proxy settings on app exit).

### Task 4: Design & Build Modern WebUI
- [ ] Create `WebUI/index.html`:
  - Header: Status badge, Start/Stop toggle, Target Process selector, search/filter bar, Clear button.
  - Main Navigation: Traffic Inspector, API Composer, Mock Rules, SSL Certificate.
  - Traffic Inspector layout: split list and inspector panel (Headers, Body with JSON beautifier, Query Params, Timing).
  - API Composer layout: Postman-style URL bar, method selector, tabs for Headers/Params/Body/Auth, Send button, Response viewer.
  - Mock Rules layout: Table of rules with toggle switches, Add/Edit modal.
  - SSL Certificate tab: Step-by-step certificate trust status and instructions.
- [ ] Create `WebUI/style.css`:
  - Premium dark theme (`#0f172a`, `#1e293b`, `#3b82f6`, `#10b981`, `#f59e0b`, `#ef4444`).
  - Crisp typography, responsive split layout, badge indicators, smooth scrollbars, clean code blocks.
- [ ] Create `WebUI/app.js`:
  - State management for captured requests, selected request, target app, mock rules.
  - JSON formatting & syntax highlighting.
  - Action "Send to Composer" to duplicate captured request into Postman tab.
  - Copy as cURL, Copy URL, Copy Body.
  - Communication bridge with C# `window.chrome.webview.postMessage`.

### Task 5: Testing & Verification
- [ ] Build project with `dotnet build` and ensure 0 errors.
- [ ] Verify local WebView2 file loading without CORS or security errors.
- [ ] Verify Proxy starting and stopping without leaving orphaned system proxy settings.
- [ ] Verify process enumeration (32-bit and 64-bit detection).
- [ ] Verify Postman-style replay requests to real public endpoints (e.g., `https://httpbin.org/get` or `https://httpbin.org/post`).
- [ ] Verify Mock Rule simulation (e.g., mock returning 500 or custom JSON).
