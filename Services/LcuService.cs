using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using HTTPRequestIT.Models;

namespace HTTPRequestIT.Services
{
    public record LcuStatus(bool Connected, int Port, string LockfilePath, string ErrorMessage);

    public class LcuService
    {
        private static readonly string[] FallbackPaths = new[]
        {
            @"D:\Games\Riot Games\League of Legends\lockfile",
            @"C:\Riot Games\League of Legends\lockfile",
            @"C:\Games\Riot Games\League of Legends\lockfile",
        };

        public event Action<CapturedRequest>? LcuEventReceived;
        public event Action? StreamStateChanged;
        public bool IsStreaming { get; private set; }

        private ClientWebSocket? _ws;
        private CancellationTokenSource? _streamCts;
        private readonly object _streamLock = new();

        private HttpClient? _client;
        private string _clientKey = "";
        private string _baseUrl = "";
        private string _authHeader = "";

        public LcuStatus GetStatus()
        {
            var found = TryDiscover(out int port, out _, out _, out string lockPath, out string error);
            return new LcuStatus(found, port, lockPath, error);
        }

        public async Task<string> GetHelpJsonAsync()
        {
            if (!TryDiscover(out int port, out string password, out _, out _, out string error))
                throw new InvalidOperationException(string.IsNullOrEmpty(error) ? "Không tìm thấy lockfile (LoL chưa chạy?)" : error);
            EnsureClient(port, password);
            using var req = new HttpRequestMessage(HttpMethod.Get, _baseUrl + "/help");
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic", _authHeader);
            using var resp = await _client!.SendAsync(req);
            resp.EnsureSuccessStatusCode();
            return await resp.Content.ReadAsStringAsync();
        }

        public async Task<ReplayResponse> SendAsync(string method, string path, string? body, string contentType = "application/json")
        {
            var result = new ReplayResponse();
            var sw = Stopwatch.StartNew();
            try
            {
                if (!TryDiscover(out int port, out string password, out _, out _, out string error))
                {
                    result.ErrorMessage = string.IsNullOrEmpty(error) ? "Không tìm thấy lockfile (LoL chưa chạy?)" : error;
                    return result;
                }

                EnsureClient(port, password);
                if (string.IsNullOrWhiteSpace(path)) path = "/";
                if (!path.StartsWith("/")) path = "/" + path;

                using var req = new HttpRequestMessage(new HttpMethod(method.ToUpperInvariant()), _baseUrl + path);
                req.Headers.Authorization = new AuthenticationHeaderValue("Basic", _authHeader);
                req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                if (!string.IsNullOrEmpty(body) && method.ToUpperInvariant() != "GET" && method.ToUpperInvariant() != "HEAD")
                    req.Content = new StringContent(body, Encoding.UTF8, string.IsNullOrWhiteSpace(contentType) ? "application/json" : contentType);

                using var resp = await _client!.SendAsync(req);
                sw.Stop();
                result.StatusCode = (int)resp.StatusCode;
                result.StatusDescription = resp.ReasonPhrase ?? resp.StatusCode.ToString();
                result.DurationMs = Math.Round(sw.Elapsed.TotalMilliseconds, 1);
                foreach (var h in resp.Headers) result.Headers[h.Key] = string.Join(", ", h.Value);
                if (resp.Content?.Headers != null)
                    foreach (var h in resp.Content.Headers)
                    {
                        result.Headers[h.Key] = string.Join(", ", h.Value);
                        if (h.Key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
                            result.ContentType = string.Join(", ", h.Value);
                    }
                if (resp.Content != null)
                {
                    byte[] bytes = await resp.Content.ReadAsByteArrayAsync();
                    result.Size = bytes.LongLength;
                    result.Body = Encoding.UTF8.GetString(bytes);
                }
            }
            catch (Exception ex)
            {
                sw.Stop();
                result.DurationMs = Math.Round(sw.Elapsed.TotalMilliseconds, 1);
                result.ErrorMessage = ex.Message;
            }
            return result;
        }

        private void EnsureClient(int port, string password)
        {
            string key = port + ":" + password;
            if (_client != null && key == _clientKey) return;
            _client?.Dispose();
            // shortcut: LCU dùng self-signed cert + phải bypass proxy của chính HTTPRequestIT, nếu không sẽ loop.
            var handler = new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = (_, _, _, _) => true,
                UseProxy = false,
            };
            _client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
            _clientKey = key;
            _baseUrl = $"https://127.0.0.1:{port}";
            _authHeader = Convert.ToBase64String(Encoding.ASCII.GetBytes("riot:" + password));
        }

        private static bool TryDiscover(out int port, out string password, out string lockPath, out string error)
        {
            return TryDiscover(out port, out password, out _, out lockPath, out error);
        }

        private static bool TryDiscover(out int port, out string password, out int pid, out string lockPath, out string error)
        {
            port = 0; password = ""; pid = 0; lockPath = ""; error = "";
            foreach (var p in EnumerateCandidatePaths())
            {
                try
                {
                    if (!File.Exists(p)) continue;
                    // lockfile có thể đang bị LoL giữ: đọc với FileShare.ReadWrite
                    string content;
                    using (var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (var sr = new StreamReader(fs)) content = sr.ReadToEnd().Trim();
                    var parts = content.Split(':');
                    // format: LeagueClient:pid:port:password:https
                    if (parts.Length >= 5 && int.TryParse(parts[2].Trim(), out int parsedPort) && !string.IsNullOrEmpty(parts[3]))
                    {
                        port = parsedPort; password = parts[3].Trim(); lockPath = p;
                        int.TryParse(parts[1].Trim(), out pid);
                        return true;
                    }
                }
                catch { }
            }
            error = "Không tìm thấy lockfile. Hãy mở League Client rồi thử lại.";
            return false;
        }

        public string StartEventStream()
        {
            lock (_streamLock)
            {
                if (IsStreaming) return "";
                if (!TryDiscover(out int port, out string password, out int pid, out _, out string error))
                    return string.IsNullOrEmpty(error) ? "Không tìm thấy lockfile (LoL chưa chạy?)" : error;
                _streamCts = new CancellationTokenSource();
                IsStreaming = true;
                _ = Task.Run(() => StreamLoopAsync(port, password, pid, _streamCts.Token));
                StreamStateChanged?.Invoke();
                return "";
            }
        }

        public void StopEventStream()
        {
            lock (_streamLock)
            {
                if (!IsStreaming) return;
                IsStreaming = false;
                try { _streamCts?.Cancel(); } catch { }
                try { _ws?.Dispose(); } catch { }
                _ws = null;
                StreamStateChanged?.Invoke();
            }
        }

        private async Task StreamLoopAsync(int port, string password, int pid, CancellationToken token)
        {
            // shortcut: không tự reconnect khi LoL restart (port đổi) — bấm Bắt lại; nâng cấp khi cần.
            try
            {
                using var ws = new ClientWebSocket();
                ws.Options.RemoteCertificateValidationCallback = (_, _, _, _) => true;
                ws.Options.Proxy = null; // bypass proxy của chính HTTPRequestIT, nếu không sẽ loop
                string auth = Convert.ToBase64String(Encoding.ASCII.GetBytes("riot:" + password));
                ws.Options.SetRequestHeader("Authorization", "Basic " + auth);
                lock (_streamLock) { _ws = ws; }
                await ws.ConnectAsync(new Uri($"wss://127.0.0.1:{port}/"), token);
                await ws.SendAsync(Encoding.UTF8.GetBytes("[5,\"OnJsonApiEvent\"]"), WebSocketMessageType.Text, true, token);

                var buf = new byte[65536];
                using var ms = new MemoryStream();
                while (!token.IsCancellationRequested && ws.State == WebSocketState.Open)
                {
                    ms.SetLength(0);
                    WebSocketReceiveResult r;
                    do
                    {
                        r = await ws.ReceiveAsync(new ArraySegment<byte>(buf), token);
                        if (r.MessageType == WebSocketMessageType.Close) return;
                        ms.Write(buf, 0, r.Count);
                    } while (!r.EndOfMessage);
                    if (r.MessageType != WebSocketMessageType.Text) continue;
                    var evt = ParseLcuEvent(Encoding.UTF8.GetString(ms.ToArray()), port, pid);
                    if (evt != null) LcuEventReceived?.Invoke(evt);
                }
            }
            catch (OperationCanceledException) { }
            catch { }
            finally
            {
                lock (_streamLock)
                {
                    if (IsStreaming) { IsStreaming = false; StreamStateChanged?.Invoke(); }
                }
            }
        }

        private static CapturedRequest? ParseLcuEvent(string json, int port, int pid)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                // format: [8, "OnJsonApiEvent", {"uri":..., "eventType":..., "data":...}]
                if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() < 3) return null;
                if (root[0].GetInt32() != 8 || root[1].GetString() != "OnJsonApiEvent") return null;
                var body = root[2];
                string uri = body.TryGetProperty("uri", out var u) ? (u.GetString() ?? "/") : "/";
                string eventType = body.TryGetProperty("eventType", out var e) ? (e.GetString() ?? "") : "";
                string data = body.TryGetProperty("data", out var d) ? d.GetRawText() : "";
                var req = new CapturedRequest
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Timestamp = DateTime.Now,
                    Method = "EVENT",
                    Url = $"https://127.0.0.1:{port}{uri}",
                    Host = $"127.0.0.1:{port}",
                    Path = uri,
                    StatusCode = 200,
                    StatusDescription = "LCU " + eventType,
                    ProcessId = pid,
                    ProcessName = "LeagueClient",
                    ContentType = "application/json",
                    ResponseBody = data,
                    ResponseSize = Encoding.UTF8.GetByteCount(data),
                };
                req.ResponseHeaders["X-LCU-Event"] = eventType;
                return req;
            }
            catch { return null; }
        }

        private static System.Collections.Generic.IEnumerable<string> EnumerateCandidatePaths()
        {
            // 1. Thư mục chứa exe đang chạy (đúng nhất khi user cài ở ổ D:\Games\...)
            foreach (var procName in new[] { "LeagueClientUx", "LeagueClient", "LeagueClientUxRender", "RiotClientServices" })
            {
                Process[] procs;
                try { procs = Process.GetProcessesByName(procName); } catch { continue; }
                foreach (var pr in procs)
                {
                    string? dir = null;
                    try { dir = Path.GetDirectoryName(pr.MainModule?.FileName); } catch { }
                    finally { try { pr.Dispose(); } catch { } }
                    if (!string.IsNullOrEmpty(dir))
                        yield return Path.Combine(dir, "lockfile");
                }
            }
            foreach (var p in FallbackPaths) yield return p;
        }
    }
}
