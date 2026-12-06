using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using HTTPRequestIT.Models;
using HTTPRequestIT.Services;
using Microsoft.Web.WebView2.Core;

namespace HTTPRequestIT
{
    public partial class MainWindow : Window
    {
        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        private const int WM_NCLBUTTONDOWN = 0xA1;
        private const int HTCAPTION = 0x2;

        private readonly MockRuleManager _mockRuleManager;
        private readonly ProxyService _proxyService;
        private readonly ProcessService _processService;
        private readonly ReplayService _replayService;
        private readonly LcuService _lcuService;
        private readonly object _fileLock = new object();

        private static readonly JsonSerializerOptions _jsonOpts = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = false
        };

        public MainWindow()
        {
            InitializeComponent();

            _mockRuleManager = new MockRuleManager();
            _proxyService = new ProxyService(_mockRuleManager);
            _processService = new ProcessService();
            _replayService = new ReplayService();
            _lcuService = new LcuService();

            // Wire up proxy capture callbacks
            _proxyService.RequestCaptured += OnRequestCaptured;
            _proxyService.ResponseCaptured += OnResponseCaptured;
            _lcuService.LcuEventReceived += OnRequestCaptured;
            _lcuService.StreamStateChanged += () => PostToWebUI("lcuStreamChanged", new { streaming = _lcuService.IsStreaming });

            this.StateChanged += MainWindow_StateChanged;
            this.Closing += MainWindow_Closing;

            InitializeWebView();
        }

        private void MainWindow_StateChanged(object? sender, EventArgs e)
        {
            if (WindowState == WindowState.Maximized)
            {
                MainGrid.Margin = new Thickness(7);
            }
            else
            {
                MainGrid.Margin = new Thickness(0);
            }
            PostToWebUI("windowStateChanged", new { isMaximized = WindowState == WindowState.Maximized });
        }

        private async void InitializeWebView()
        {
            try
            {
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string udata = Path.Combine(localAppData, "HTTPRequestIT", "WebView2");
                Directory.CreateDirectory(udata);

                var env = await CoreWebView2Environment.CreateAsync(null, udata);
                await webView.EnsureCoreWebView2Async(env);

                // Disable default context menu & browser accelerator keys for clean app feel
                webView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
                webView.CoreWebView2.Settings.AreDevToolsEnabled = true;

                webView.CoreWebView2.WebMessageReceived += WebView_WebMessageReceived;

                string appDir = AppDomain.CurrentDomain.BaseDirectory;
                string indexPath = Path.Combine(appDir, "WebUI", "index.html");

                if (File.Exists(indexPath))
                {
                    string fileUri = new Uri(indexPath).AbsoluteUri;
                    webView.CoreWebView2.Navigate(fileUri);
                }
                else
                {
                    MessageBox.Show($"Could not find WebUI/index.html at:\n{indexPath}", "HTTPRequestIT", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error initializing WebView2: {ex.Message}", "HTTPRequestIT Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnRequestCaptured(CapturedRequest req)
        {
            PostToWebUI("requestCaptured", req);
            AutoLogToFile("REQUEST", req);
        }

        private void OnResponseCaptured(CapturedRequest req)
        {
            PostToWebUI("responseCaptured", req);
            AutoLogToFile("RESPONSE", req);
        }

        private void AutoLogToFile(string phase, CapturedRequest req)
        {
            try
            {
                var entry = new
                {
                    phase,
                    time = req.Timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff"),
                    id = req.Id,
                    method = req.Method,
                    url = req.Url,
                    host = req.Host,
                    path = req.Path,
                    statusCode = req.StatusCode,
                    statusDescription = req.StatusDescription,
                    process = req.ProcessName,
                    headers = req.RequestHeaders,
                    responseHeaders = req.ResponseHeaders,
                    body = req.RequestBody,
                    responseBody = req.ResponseBody
                };
                string line = JsonSerializer.Serialize(entry, _jsonOpts) + Environment.NewLine;
                lock (_fileLock)
                {
                    string p1 = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "captured_traffic.jsonl");
                    File.AppendAllText(p1, line, Encoding.UTF8);
                }
            }
            catch { }
        }

        private void PostToWebUI(string action, object data)
        {
            try
            {
                Dispatcher.InvokeAsync(() =>
                {
                    if (webView.CoreWebView2 != null)
                    {
                        string json = JsonSerializer.Serialize(new { action, data }, _jsonOpts);
                        webView.CoreWebView2.PostWebMessageAsJson(json);
                    }
                });
            }
            catch { }
        }

        private async void WebView_WebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                using var doc = JsonDocument.Parse(e.WebMessageAsJson);
                var root = doc.RootElement;
                if (!root.TryGetProperty("command", out var cmdEl)) return;
                string command = cmdEl.GetString() ?? "";

                switch (command)
                {
                    case "init":
                        SendInitialState();
                        break;

                    case "windowDrag":
                        Dispatcher.Invoke(() =>
                        {
                            var helper = new System.Windows.Interop.WindowInteropHelper(this);
                            ReleaseCapture();
                            SendMessage(helper.Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
                        });
                        break;

                    case "windowMinimize":
                        Dispatcher.Invoke(() => WindowState = WindowState.Minimized);
                        break;

                    case "windowMaximize":
                        Dispatcher.Invoke(() =>
                        {
                            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                        });
                        break;

                    case "windowClose":
                        Dispatcher.Invoke(Close);
                        break;

                    case "startCapture":
                        _proxyService.Start();
                        PostToWebUI("statusChanged", new { isRunning = _proxyService.IsRunning });
                        break;

                    case "launchWithProxy":
                        {
                            try
                            {
                                // Phai co proxy truoc, app moi co noi de ket noi qua 127.0.0.1:8888
                                if (!_proxyService.IsRunning)
                                {
                                    _proxyService.Start();
                                    PostToWebUI("statusChanged", new { isRunning = _proxyService.IsRunning });
                                }

                                string caPem = _proxyService.ExportRootCertificatePem();
                                var dlg = new Microsoft.Win32.OpenFileDialog
                                {
                                    Title = "Chọn ứng dụng cần chạy qua proxy",
                                    Filter = "Ứng dụng (*.exe)|*.exe",
                                    CheckFileExists = true
                                };
                                if (dlg.ShowDialog(this) == true)
                                {
                                    int launchedPid = AppLauncherService.LaunchWithProxy(dlg.FileName, "", _proxyService.ProxyPort, caPem);
                                    string appName = Path.GetFileNameWithoutExtension(dlg.FileName);
                                    _proxyService.TargetProcessId = launchedPid;
                                    _proxyService.TargetProcessName = appName;
                                    _proxyService.TrackProcess(launchedPid);

                                    lock (_fileLock)
                                    {
                                        try
                                        {
                                            string p1 = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "captured_traffic.jsonl");
                                            if (File.Exists(p1)) File.Delete(p1);
                                        }
                                        catch { }
                                    }

                                    PostToWebUI("targetProcessChanged", new { pid = launchedPid, name = appName });
                                    PostToWebUI("appLaunched", new { ok = true, pid = launchedPid, exePath = dlg.FileName, appName });
                                }
                            }
                            catch (Exception ex)
                            {
                                PostToWebUI("error", new { message = "Không chạy được app qua proxy: " + ex.Message });
                            }
                        }
                        break;

                    case "stopCapture":
                        _proxyService.Stop();
                        PostToWebUI("statusChanged", new { isRunning = _proxyService.IsRunning });
                        break;

                    case "exportLogs":
                        ExportCapturedLogs(root);
                        break;

                    case "getProcesses":
                        await Task.Run(() =>
                        {
                            var procs = _processService.GetRunningProcesses();
                            PostToWebUI("processesLoaded", procs);
                        });
                        break;

                    case "setTargetProcess":
                        int pid = root.GetProperty("pid").GetInt32();
                        string pName = root.GetProperty("name").GetString() ?? "";
                        _proxyService.TargetProcessId = pid;
                        _proxyService.TargetProcessName = pName;
                        if (pid == 0 && string.IsNullOrEmpty(pName))
                        {
                            _proxyService.ClearTrackedProcesses();
                        }
                        else if (pid > 0)
                        {
                            _proxyService.TrackProcess(pid);
                        }
                        PostToWebUI("targetProcessChanged", new { pid, name = pName });
                        break;

                    case "getMockRules":
                        PostToWebUI("mockRulesLoaded", _mockRuleManager.GetAllRules());
                        break;

                    case "saveMockRule":
                        if (root.TryGetProperty("rule", out var ruleEl))
                        {
                            var rule = JsonSerializer.Deserialize<MockRule>(ruleEl.GetRawText(), _jsonOpts);
                            if (rule != null)
                            {
                                _mockRuleManager.SaveRule(rule);
                                PostToWebUI("mockRulesLoaded", _mockRuleManager.GetAllRules());
                            }
                        }
                        break;

                    case "deleteMockRule":
                        string delId = root.GetProperty("id").GetString() ?? "";
                        _mockRuleManager.DeleteRule(delId);
                        PostToWebUI("mockRulesLoaded", _mockRuleManager.GetAllRules());
                        break;

                    case "toggleMockRule":
                        string togId = root.GetProperty("id").GetString() ?? "";
                        bool isEn = root.GetProperty("isEnabled").GetBoolean();
                        _mockRuleManager.ToggleRule(togId, isEn);
                        PostToWebUI("mockRulesLoaded", _mockRuleManager.GetAllRules());
                        break;

                    case "sendReplay":
                        if (root.TryGetProperty("request", out var reqEl))
                        {
                            var replayReq = JsonSerializer.Deserialize<ReplayRequest>(reqEl.GetRawText(), _jsonOpts);
                            if (replayReq != null)
                            {
                                var replayResp = await _replayService.SendRequestAsync(replayReq);
                                PostToWebUI("replayResult", replayResp);
                            }
                        }
                        break;

                    case "getCertStatus":
                        bool isTrusted = _proxyService.IsRootCertificateTrusted();
                        PostToWebUI("certStatus", new { isTrusted });
                        break;

                    case "trustCert":
                        _proxyService.TrustRootCertificate();
                        bool trustedAfter = _proxyService.IsRootCertificateTrusted();
                        PostToWebUI("certStatus", new { isTrusted = trustedAfter });
                        break;

                    case "removeCert":
                        _proxyService.RemoveRootCertificate();
                        bool trustedRemoved = _proxyService.IsRootCertificateTrusted();
                        PostToWebUI("certStatus", new { isTrusted = trustedRemoved });
                        break;

                    case "resetSystemProxy":
                        _proxyService.Stop();
                        SystemProxyManager.ForceDisableProxy();
                        PostToWebUI("statusChanged", new { isRunning = false });
                        break;

                    case "getLcuStatus":
                        {
                            var st = _lcuService.GetStatus();
                            PostToWebUI("lcuStatus", new { connected = st.Connected, port = st.Port, lockfilePath = st.LockfilePath, errorMessage = st.ErrorMessage });
                        }
                        break;

                    case "lcuSend":
                        {
                            string method = root.TryGetProperty("method", out var mEl) ? (mEl.GetString() ?? "GET") : "GET";
                            string path = root.TryGetProperty("path", out var pEl) ? (pEl.GetString() ?? "/") : "/";
                            string body = root.TryGetProperty("body", out var bEl) ? (bEl.GetString() ?? "") : "";
                            var lcuResp = await _lcuService.SendAsync(method, path, body);
                            PostToWebUI("replayResult", lcuResp);
                        }
                        break;

                    case "startLcuStream":
                        {
                            string err = _lcuService.StartEventStream();
                            if (!string.IsNullOrEmpty(err)) PostToWebUI("error", new { message = err });
                            else PostToWebUI("lcuStreamChanged", new { streaming = true });
                        }
                        break;

                    case "stopLcuStream":
                        _lcuService.StopEventStream();
                        PostToWebUI("lcuStreamChanged", new { streaming = false });
                        break;
                }
            }
            catch (Exception ex)
            {
                PostToWebUI("error", new { message = ex.Message });
            }
        }

        private void ExportCapturedLogs(JsonElement root)
        {
            try
            {
                string json = "";
                int requestCount = 0;
                if (root.TryGetProperty("requests", out var reqsEl))
                {
                    json = reqsEl.GetRawText();
                    if (reqsEl.ValueKind == JsonValueKind.Array)
                    {
                        requestCount = reqsEl.GetArrayLength();
                    }
                }

                if (string.IsNullOrWhiteSpace(json) || json == "[]" || requestCount == 0)
                {
                    MessageBox.Show("Chưa có request nào trong danh sách để xuất log!", "Thông Báo", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                try
                {
                    using var doc = JsonDocument.Parse(json);
                    json = JsonSerializer.Serialize(doc.RootElement, new JsonSerializerOptions
                    {
                        WriteIndented = true,
                        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                    });
                }
                catch { }

                // Thu muc Downloads cua nguoi dung
                string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string downloadsDir = Path.Combine(userProfile, "Downloads");
                if (!Directory.Exists(downloadsDir))
                {
                    Directory.CreateDirectory(downloadsDir);
                }

                // Xoa toan bo log cu trong Downloads (captured_traffic*.json va captured_traffic*.jsonl)
                // de tranh bi them (1), (2)... vao ten file
                try
                {
                    foreach (var oldFile in Directory.GetFiles(downloadsDir, "captured_traffic*.*"))
                    {
                        try { File.Delete(oldFile); } catch { }
                    }
                }
                catch { }

                string exportFile = Path.Combine(downloadsDir, "captured_traffic.json");
                File.WriteAllText(exportFile, json, Encoding.UTF8);

                // Dong thoi luu ban tai thu muc ung dung
                string appDir = AppDomain.CurrentDomain.BaseDirectory;
                if (Directory.Exists(appDir))
                {
                    try
                    {
                        string appExport = Path.Combine(appDir, "captured_traffic.json");
                        File.WriteAllText(appExport, json, Encoding.UTF8);
                    }
                    catch { }
                }

                MessageBox.Show(
                    $"Đã xuất toàn bộ log ({requestCount} requests đầy đủ thông tin) thành công vào:\n{exportFile}\n\n(Tất cả file log cũ trong thư mục Downloads đã được xoá sạch)",
                    "Xuất Log Thành Công", MessageBoxButton.OK, MessageBoxImage.Information);

                try
                {
                    Process.Start("explorer.exe", $"/select,\"{exportFile}\"");
                }
                catch { }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Lỗi khi xuất log: {ex.Message}", "Lỗi Xuất Log", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void SendInitialState()
        {
            var lcu = _lcuService.GetStatus();
            PostToWebUI("initialState", new
            {
                isRunning = _proxyService.IsRunning,
                port = _proxyService.ProxyPort,
                targetPid = _proxyService.TargetProcessId,
                targetProcessName = _proxyService.TargetProcessName,
                isCertTrusted = _proxyService.IsRootCertificateTrusted(),
                mockRules = _mockRuleManager.GetAllRules(),
                isMaximized = WindowState == WindowState.Maximized,
                lcuConnected = lcu.Connected,
                lcuPort = lcu.Port,
                lcuStreaming = _lcuService.IsStreaming
            });
        }

        private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            try
            {
                _lcuService.StopEventStream();
                _proxyService.Stop();
                SystemProxyManager.ForceDisableProxy();
            }
            catch { }
        }
    }
}
