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

                // 2. Specific Target Process: NEVER decrypt non-target apps!
                // This prevents Discord, Spotify, Steam, WhatsApp, etc. from failing certificate pinning!
                if (TargetProcessId > 0 && pid != TargetProcessId)
                {
                    e.DecryptSsl = false;
                    return Task.CompletedTask;
                }
                if (!string.IsNullOrEmpty(TargetProcessName) && !string.Equals(pName, TargetProcessName, StringComparison.OrdinalIgnoreCase))
                {
                    e.DecryptSsl = false;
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
            if (TargetProcessId > 0 && pid != TargetProcessId)
            {
                return; // Pass-through
            }
            if (!string.IsNullOrEmpty(TargetProcessName) && !string.Equals(pName, TargetProcessName, StringComparison.OrdinalIgnoreCase))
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
