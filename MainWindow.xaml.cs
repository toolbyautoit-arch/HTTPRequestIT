using System;
using System.IO;
using System.Runtime.InteropServices;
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
                await webView.EnsureCoreWebView2Async(null);

                // Disable default context menu & browser accelerator keys for clean app feel
                webView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
                webView.CoreWebView2.Settings.AreDevToolsEnabled = true;

                webView.CoreWebView2.WebMessageReceived += WebView_WebMessageReceived;

                string appDir = AppDomain.CurrentDomain.BaseDirectory;
                string indexPath = Path.Combine(appDir, "WebUI", "index.html");

                if (File.Exists(indexPath))
                {
                    webView.CoreWebView2.Navigate(indexPath);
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
        }

        private void OnResponseCaptured(CapturedRequest req)
        {
            PostToWebUI("responseCaptured", req);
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

                    case "stopCapture":
                        _proxyService.Stop();
                        PostToWebUI("statusChanged", new { isRunning = _proxyService.IsRunning });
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