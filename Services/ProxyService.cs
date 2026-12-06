using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Tasks;
using HTTPRequestIT.Models;
using Microsoft.Win32;
using Titanium.Web.Proxy;
using Titanium.Web.Proxy.EventArguments;
using Titanium.Web.Proxy.Http;
using Titanium.Web.Proxy.Models;

namespace HTTPRequestIT.Services
{
    public class ProxyService
    {
        [DllImport("wininet.dll", SetLastError = true)]
        private static extern bool InternetSetOption(IntPtr hInternet, int dwOption, IntPtr lpBuffer, int dwBufferLength);

        private const int INTERNET_OPTION_SETTINGS_CHANGED = 39;
        private const int INTERNET_OPTION_REFRESH = 37;

        private ProxyServer? _proxyServer;
        private ExplicitProxyEndPoint? _explicitEndPoint;
        private readonly MockRuleManager _mockRuleManager;
        private readonly Dictionary<int, string> _processNameCache = new();
        private readonly object _processLock = new();
        private readonly HashSet<int> _trackedPids = new();
        private Dictionary<int, int> _parentProcessMap = new();
        private Dictionary<int, string> _processNameByPidMap = new();
        private DateTime _lastProcessSnapshotTime = DateTime.MinValue;
        private readonly object _snapshotLock = new();

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct PROCESSENTRY32
        {
            const int MAX_PATH = 260;
            public uint dwSize;
            public uint cntUsage;
            public uint th32ProcessID;
            public IntPtr th32DefaultHeapID;
            public uint th32ModuleID;
            public uint cntThreads;
            public uint th32ParentProcessID;
            public int pcPriClassBase;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MAX_PATH)]
            public string szExeFile;
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool Process32First(IntPtr hSnapshot, ref PROCESSENTRY32 lppe);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool Process32Next(IntPtr hSnapshot, ref PROCESSENTRY32 lppe);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        private const uint TH32CS_SNAPPROCESS = 0x00000002;

        public void TrackProcess(int pid)
        {
            if (pid > 0)
            {
                lock (_processLock)
                {
                    _trackedPids.Add(pid);
                }
            }
        }

        public void ClearTrackedProcesses()
        {
            lock (_processLock)
            {
                _trackedPids.Clear();
            }
        }

        private void RefreshProcessHierarchyIfNeeded()
        {
            if ((DateTime.Now - _lastProcessSnapshotTime).TotalSeconds < 2.0 && _parentProcessMap.Count > 0)
            {
                return;
            }

            lock (_snapshotLock)
            {
                if ((DateTime.Now - _lastProcessSnapshotTime).TotalSeconds < 2.0 && _parentProcessMap.Count > 0)
                {
                    return;
                }

                var map = new Dictionary<int, int>();
                var names = new Dictionary<int, string>();
                IntPtr hSnapshot = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
                if (hSnapshot != IntPtr.Zero && hSnapshot != (IntPtr)(-1))
                {
                    try
                    {
                        var pe = new PROCESSENTRY32();
                        pe.dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32));
                        if (Process32First(hSnapshot, ref pe))
                        {
                            do
                            {
                                int pid = (int)pe.th32ProcessID;
                                int ppid = (int)pe.th32ParentProcessID;
                                map[pid] = ppid;
                                names[pid] = pe.szExeFile;
                            } while (Process32Next(hSnapshot, ref pe));
                        }
                    }
                    catch { }
                    finally
                    {
                        CloseHandle(hSnapshot);
                    }
                }

                _parentProcessMap = map;
                _processNameByPidMap = names;
                _lastProcessSnapshotTime = DateTime.Now;
            }
        }

        public bool IsChildOrDescendant(int childPid, int ancestorPid)
        {
            if (childPid <= 0 || ancestorPid <= 0) return false;
            if (childPid == ancestorPid) return true;

            try
            {
                RefreshProcessHierarchyIfNeeded();
                var map = _parentProcessMap;

                int current = childPid;
                int maxHops = 20;
                while (maxHops-- > 0 && map.TryGetValue(current, out int parent) && parent > 0 && parent != current)
                {
                    if (parent == ancestorPid) return true;
                    current = parent;
                }
            }
            catch { }

            return false;
        }

        /// <summary>
        /// Kiem tra xem childPid co phai la con/chau cua bat ky tien trinh nao mang ten targetProcessName khong.
        /// Giup nhan dien 100% tat ca tien trinh con (node.exe, bun.exe, python.exe, engine magpie...)
        /// duoc sinh ra tu app Electron ma khong phu thuoc vao launcher PID da thoat.
        /// </summary>
        public bool IsDescendantOfProcessNamed(int childPid, string targetProcessName)
        {
            if (childPid <= 0 || string.IsNullOrEmpty(targetProcessName)) return false;

            try
            {
                RefreshProcessHierarchyIfNeeded();
                var map = _parentProcessMap;
                var names = _processNameByPidMap;

                string targetClean = targetProcessName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                    ? Path.GetFileNameWithoutExtension(targetProcessName)
                    : targetProcessName;

                int current = childPid;
                int maxHops = 25;
                while (maxHops-- > 0 && map.TryGetValue(current, out int parent) && parent > 0 && parent != current)
                {
                    if (names.TryGetValue(parent, out var pName))
                    {
                        string pClean = pName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                            ? Path.GetFileNameWithoutExtension(pName)
                            : pName;

                        if (string.Equals(pClean, targetClean, StringComparison.OrdinalIgnoreCase) ||
                            pClean.IndexOf(targetClean, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            return true;
                        }
                    }
                    current = parent;
                }
            }
            catch { }

            return false;
        }

        public bool ShouldProcessRequest(int pid, string pName)
        {
            // 1. Neu khong dat muc tieu: bat tat ca request
            if (TargetProcessId <= 0 && string.IsNullOrEmpty(TargetProcessName))
            {
                return true;
            }

            // 2. Khi tool dang chay o che do doc lap (khong phai system proxy) va da launch app qua proxy:
            // Tat ca traffic den cong proxy 8888 deu den tu app duoc launch (hoac cac tien trinh con cua no).
            if (!IsSystemProxy && _trackedPids.Count > 0)
            {
                return true;
            }

            // 3. Neu pid <= 0 (socket port chua kip map): khong bo qua neu co app muc tieu
            if (pid <= 0)
            {
                if (_trackedPids.Count > 0 || !string.IsNullOrEmpty(TargetProcessName))
                {
                    return true;
                }
            }

            // 4. Khop theo ten tien trinh (bo qua .exe va khong phan biet hoa thuong)
            if (!string.IsNullOrEmpty(TargetProcessName))
            {
                string targetClean = TargetProcessName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                    ? Path.GetFileNameWithoutExtension(TargetProcessName)
                    : TargetProcessName;

                string currentClean = pName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                    ? Path.GetFileNameWithoutExtension(pName)
                    : pName;

                if (string.Equals(currentClean, targetClean, StringComparison.OrdinalIgnoreCase) ||
                    currentClean.IndexOf(targetClean, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }

                // 5. Khop neu pid la tien trinh con/chau cua bat ky process nao mang ten TargetProcessName
                if (pid > 0 && IsDescendantOfProcessNamed(pid, targetClean))
                {
                    return true;
                }
            }

            // 6. Khop theo danh sach _trackedPids (cac process duoc launch truc tiep hoac tien trinh con cua chung)
            lock (_processLock)
            {
                if (_trackedPids.Count > 0)
                {
                    if (_trackedPids.Contains(pid)) return true;
                    foreach (var tPid in _trackedPids)
                    {
                        if (IsChildOrDescendant(pid, tPid)) return true;
                    }
                }
            }

            // 7. Khop theo PID goc duoc chon
            if (TargetProcessId > 0 && pid == TargetProcessId)
            {
                return true;
            }

            // 8. Khop neu pid la tien trinh con cua TargetProcessId
            if (TargetProcessId > 0 && pid > 0 && IsChildOrDescendant(pid, TargetProcessId))
            {
                return true;
            }

            return false;
        }

        private string? _previousProxyOverride;

        // Windows Network Connectivity Status Indicator (NCSI) & Update hosts to bypass SSL decryption
        private static readonly HashSet<string> _ncsiHosts = new(StringComparer.OrdinalIgnoreCase)
        {
            "www.msftconnecttest.com",
            "ipv6.msftconnecttest.com",
            "www.msftncsi.com",
            "ipv6.msftncsi.com",
            "dns.msftncsi.com",
            "slscr.update.microsoft.com",
            "fe3.delivery.mp.microsoft.com"
        };

        public bool IsRunning { get; private set; }
        public int ProxyPort { get; set; } = 8888;
        public bool IsSystemProxy { get; set; } = true;
        public int TargetProcessId { get; set; } = 0; // 0 = capture all
        public string TargetProcessName { get; set; } = "";

        public event Action<CapturedRequest>? RequestCaptured;
        public event Action<CapturedRequest>? ResponseCaptured;

        public ProxyService(MockRuleManager mockRuleManager)
        {
            _mockRuleManager = mockRuleManager;
        }

        public void Start()
        {
            if (IsRunning) return;

            // Bao loi ro rang neu cong bi chiem (thuong do con mot ban HTTPRequestIT khac dang chay)
            // thay vi de Titanium nem loi kho hieu.
            try
            {
                var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, ProxyPort);
                probe.Start();
                probe.Stop();
            }
            catch
            {
                throw new InvalidOperationException(
                    $"Cổng {ProxyPort} đang bị một tiến trình khác chiếm — có thể còn một bản HTTPRequestIT khác đang chạy. " +
                    "Hãy đóng bản đó (Task Manager → HTTPRequestIT.exe) rồi bấm Bắt Đầu lại.");
            }

            try
            {
                _proxyServer = new ProxyServer();
                _proxyServer.CertificateManager.EnsureRootCertificate();

                // If not trusted, auto-trust root certificate so client apps don't get SSL errors
                if (!IsRootCertificateTrusted())
                {
                    try { _proxyServer.CertificateManager.TrustRootCertificate(); } catch { }
                }

                _proxyServer.BeforeRequest += OnBeforeRequest;
                _proxyServer.BeforeResponse += OnBeforeResponse;
                _proxyServer.ServerCertificateValidationCallback += OnServerCertificateValidation;

                _explicitEndPoint = new ExplicitProxyEndPoint(IPAddress.Any, ProxyPort, true);
                _explicitEndPoint.BeforeTunnelConnectRequest += OnBeforeTunnelConnectRequest;
                _proxyServer.AddEndPoint(_explicitEndPoint);
                _proxyServer.Start();

                if (IsSystemProxy)
                {
                    _proxyServer.SetAsSystemHttpProxy(_explicitEndPoint);
                    _proxyServer.SetAsSystemHttpsProxy(_explicitEndPoint);

                    // Force Windows WinINet to capture localhost and 127.0.0.1
                    ConfigureLoopbackProxy();
                }

                IsRunning = true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to start proxy: {ex.Message}");
                Stop();
                throw;
            }
        }

        public void Stop()
        {
            if (!IsRunning && _proxyServer == null)
            {
                SystemProxyManager.ForceDisableProxy();
                return;
            }

            try
            {
                if (IsSystemProxy && _proxyServer != null)
                {
                    _proxyServer.DisableSystemHttpProxy();
                    _proxyServer.DisableSystemHttpsProxy();
                }
            }
            catch { }

            // Restore loopback proxy settings in WinINet and clear system proxy
            RestoreLoopbackProxy();
            SystemProxyManager.ForceDisableProxy();

            try
            {
                if (_explicitEndPoint != null)
                {
                    _explicitEndPoint.BeforeTunnelConnectRequest -= OnBeforeTunnelConnectRequest;
                }

                if (_proxyServer != null)
                {
                    _proxyServer.BeforeRequest -= OnBeforeRequest;
                    _proxyServer.BeforeResponse -= OnBeforeResponse;
                    _proxyServer.ServerCertificateValidationCallback -= OnServerCertificateValidation;
                    _proxyServer.Stop();
                    _proxyServer.Dispose();
                }
            }
            catch { }

            _proxyServer = null;
            IsRunning = false;
        }

        private void ConfigureLoopbackProxy()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", true);
                if (key != null)
                {
                    _previousProxyOverride = key.GetValue("ProxyOverride") as string;
                    // "<-loopback>" tells Windows WinINet to NOT bypass loopback / 127.0.0.1 / localhost
                    key.SetValue("ProxyOverride", "<-loopback>");
                    RefreshWinInetSettings();
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to configure ProxyOverride: {ex.Message}");
            }
        }

        private void RestoreLoopbackProxy()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", true);
                if (key != null)
                {
                    if (_previousProxyOverride != null)
                    {
                        key.SetValue("ProxyOverride", _previousProxyOverride);
                    }
                    else
                    {
                        key.DeleteValue("ProxyOverride", false);
                    }
                    RefreshWinInetSettings();
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to restore ProxyOverride: {ex.Message}");
            }
        }

        private static void RefreshWinInetSettings()
        {
            try
            {
                InternetSetOption(IntPtr.Zero, INTERNET_OPTION_SETTINGS_CHANGED, IntPtr.Zero, 0);
                InternetSetOption(IntPtr.Zero, INTERNET_OPTION_REFRESH, IntPtr.Zero, 0);
            }
            catch { }
        }

        public void TrustRootCertificate()
        {
            try
            {
                _proxyServer?.CertificateManager.TrustRootCertificate();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to trust root cert: {ex.Message}");
            }
        }

        /// <summary>
        /// Xuat root CA dang PEM (cho NODE_EXTRA_CA_CERTS / SSL_CERT_FILE / REQUESTS_CA_BUNDLE
        /// khi launch app qua proxy — Node khong doc cert store cua Windows).
        /// </summary>
        public string ExportRootCertificatePem()
        {
            ProxyServer? tmp = null;
            try
            {
                X509Certificate2? root;
                if (_proxyServer != null)
                {
                    _proxyServer.CertificateManager.EnsureRootCertificate();
                    root = _proxyServer.CertificateManager.RootCertificate;
                }
                else
                {
                    // Proxy chua chay: dung instance tam — Titanium tai/tao cung file pfx nen cung CA
                    tmp = new ProxyServer();
                    tmp.CertificateManager.EnsureRootCertificate();
                    root = tmp.CertificateManager.RootCertificate;
                }

                if (root == null)
                {
                    throw new InvalidOperationException("Root certificate chua duoc tao.");
                }

                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HTTPRequestIT");
                Directory.CreateDirectory(dir);
                string pemPath = Path.Combine(dir, "proxy-root-ca.pem");
                string b64 = Convert.ToBase64String(root.Export(X509ContentType.Cert), Base64FormattingOptions.InsertLineBreaks);
                File.WriteAllText(pemPath, $"-----BEGIN CERTIFICATE-----{Environment.NewLine}{b64}{Environment.NewLine}-----END CERTIFICATE-----{Environment.NewLine}");
                return pemPath;
            }
            finally
            {
                try { tmp?.Dispose(); } catch { }
            }
        }

        public void RemoveRootCertificate()
        {
            try
            {
                string issuer = _proxyServer?.CertificateManager?.RootCertificate?.Issuer ?? "Titanium";
                using var store = new X509Store(StoreName.Root, StoreLocation.CurrentUser);
                store.Open(OpenFlags.ReadWrite);
                var certs = store.Certificates.Find(X509FindType.FindBySubjectName, issuer, false);
                foreach (var cert in certs)
                {
                    store.Remove(cert);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to remove root cert: {ex.Message}");
            }
        }

        public bool IsRootCertificateTrusted()
        {
            try
            {
                string issuer = _proxyServer?.CertificateManager?.RootCertificate?.Issuer ?? "Titanium";
                using var store = new X509Store(StoreName.Root, StoreLocation.CurrentUser);
                store.Open(OpenFlags.ReadOnly);
                var certs = store.Certificates.Find(X509FindType.FindBySubjectName, issuer, false);
                return certs.Count > 0;
            }
            catch
            {
                return false;
            }
        }

        private Task OnServerCertificateValidation(object sender, CertificateValidationEventArgs e)
        {
            // For testing & API inspection tools, trust upstream certs so self-signed local dev servers (https://localhost:xxxx) work cleanly
            e.IsValid = true;
            return Task.CompletedTask;
        }

        private Task OnBeforeTunnelConnectRequest(object sender, TunnelConnectSessionEventArgs e)
        {
            try
            {
                int pid = 0;
                try { pid = e.HttpClient.ProcessId.Value; } catch { }
                string pName = GetProcessName(pid);
                string host = e.HttpClient.Request.RequestUri.Host;

                // 1. Bypass Windows NCSI & connectivity probes so Windows NEVER says "No Internet Connection"
                if (_ncsiHosts.Contains(host) || host.EndsWith(".msftconnecttest.com", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".msftncsi.com", StringComparison.OrdinalIgnoreCase))
                {
                    e.DecryptSsl = false;
                    return Task.CompletedTask;
                }

                // 2. Kiem tra xem request co thuoc ve target process hoac duoc phep bat hay khong
                // Neu khong phai target app: KHONG decrypt SSL de tranh loi certificate pinning voi Discord, Steam, Spotify...
                if (!ShouldProcessRequest(pid, pName))
                {
                    // Chi tat DecryptSsl khi xac dinh chac chan pid > 0 va khong phai target app.
                    // Neu pid <= 0 (chua kip map port), giu DecryptSsl = true de khong lam mat ket noi tu target app.
                    if (pid > 0)
                    {
                        e.DecryptSsl = false;
                    }
                    return Task.CompletedTask;
                }
            }
            catch { }

            return Task.CompletedTask;
        }

        private async Task OnBeforeRequest(object sender, SessionEventArgs e)
        {
            int pid = 0;
            try
            {
                pid = e.HttpClient.ProcessId.Value;
            }
            catch { }

            string pName = GetProcessName(pid);
            string host = e.HttpClient.Request.RequestUri.Host;

            // Ignore NCSI probes
            if (_ncsiHosts.Contains(host) || host.EndsWith(".msftconnecttest.com", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".msftncsi.com", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            // Filtering by process if specified
            if (!ShouldProcessRequest(pid, pName))
            {
                return; // Pass-through
            }

            string url = e.HttpClient.Request.Url;
            string method = e.HttpClient.Request.Method;

            // Check Mock Rules
            if (_mockRuleManager.TryMatchRule(url, method, out var rule) && rule != null)
            {
                if (rule.DelayMs > 0)
                {
                    await Task.Delay(rule.DelayMs);
                }

                var mockReq = new CapturedRequest
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Timestamp = DateTime.Now,
                    Method = method,
                    Url = url,
                    Host = e.HttpClient.Request.RequestUri.Host,
                    Path = e.HttpClient.Request.RequestUri.PathAndQuery,
                    StatusCode = rule.StatusCode,
                    StatusDescription = "Mocked",
                    ProcessId = pid,
                    ProcessName = pName,
                    IsMocked = true,
                    ResponseBody = rule.ResponseBody
                };

                // Read request body if available
                if (e.HttpClient.Request.HasBody)
                {
                    try { mockReq.RequestBody = await e.GetRequestBodyAsString(); } catch { }
                }

                foreach (var h in e.HttpClient.Request.Headers)
                {
                    mockReq.RequestHeaders[h.Name] = h.Value;
                }
                foreach (var h in rule.ResponseHeaders)
                {
                    mockReq.ResponseHeaders[h.Key] = h.Value;
                }

                // Return mocked response
                var respHeaders = new List<HttpHeader>();
                foreach (var kvp in rule.ResponseHeaders)
                {
                    respHeaders.Add(new HttpHeader(kvp.Key, kvp.Value));
                }

                e.GenericResponse(rule.ResponseBody, (HttpStatusCode)rule.StatusCode, respHeaders);
                RequestCaptured?.Invoke(mockReq);
                return;
            }

            // Normal capture
            var captured = new CapturedRequest
            {
                Id = Guid.NewGuid().ToString("N"),
                Timestamp = DateTime.Now,
                Method = method,
                Url = url,
                Host = e.HttpClient.Request.RequestUri.Host,
                Path = e.HttpClient.Request.RequestUri.PathAndQuery,
                ProcessId = pid,
                ProcessName = pName
            };

            // Tranh loi desynchronize stream tren ket noi keep-alive cua Titanium khi client (nhu Node.js Undici)
            // gui request tiep theo (POST /chat/completions) sau cac response lon (GET /models 500KB Brotli).
            try
            {
                e.HttpClient.Request.Headers.RemoveHeader("Connection");
                e.HttpClient.Request.Headers.AddHeader("Connection", "close");
            }
            catch { }

            foreach (var h in e.HttpClient.Request.Headers)
            {
                captured.RequestHeaders[h.Name] = h.Value;
            }

            if (e.HttpClient.Request.HasBody)
            {
                try
                {
                    captured.RequestBody = await e.GetRequestBodyAsString();
                }
                catch { }
            }

            // Store in UserData to associate with response
            e.UserData = captured;
            RequestCaptured?.Invoke(captured);
        }

        private async Task OnBeforeResponse(object sender, SessionEventArgs e)
        {
            if (e.UserData is not CapturedRequest captured)
            {
                return;
            }

            try
            {
                captured.StatusCode = e.HttpClient.Response.StatusCode;
                captured.StatusDescription = e.HttpClient.Response.StatusDescription;
                captured.DurationMs = Math.Round((DateTime.Now - captured.Timestamp).TotalMilliseconds, 1);

                foreach (var h in e.HttpClient.Response.Headers)
                {
                    captured.ResponseHeaders[h.Name] = h.Value;
                    if (h.Name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
                    {
                        captured.ContentType = h.Value;
                    }
                }

                if (e.HttpClient.Response.HasBody)
                {
                    try
                    {
                        string body = await e.GetResponseBodyAsString();
                        captured.ResponseBody = body;
                        captured.ResponseSize = Encoding.UTF8.GetByteCount(body);
                    }
                    catch { }
                }

                // Buoc dong socket o muc HTTP de Titanium khong tai su dung socket keep-alive bi lech frame
                try
                {
                    e.HttpClient.Response.Headers.RemoveHeader("Connection");
                    e.HttpClient.Response.Headers.AddHeader("Connection", "close");
                }
                catch { }

                ResponseCaptured?.Invoke(captured);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error processing response: {ex.Message}");
            }
        }

        private string GetProcessName(int pid)
        {
            if (pid <= 0) return "Unknown";
            lock (_processLock)
            {
                if (_processNameCache.TryGetValue(pid, out var cached)) return cached;

                try
                {
                    using var p = Process.GetProcessById(pid);
                    string name = p.ProcessName;
                    _processNameCache[pid] = name;
                    return name;
                }
                catch
                {
                    return "PID: " + pid;
                }
            }
        }
    }
}
