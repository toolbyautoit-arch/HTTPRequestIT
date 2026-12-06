using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace HTTPRequestIT.Services
{
    /// <summary>
    /// Khoi dong mot ung dung voi moi truong ep buoc di qua proxy cua tool.
    /// Muc dich: bat duoc traffic cua cac app KHONG tuan thu Windows system proxy
    /// (Node.js worker nhu Qoder agent, AI agent CLI, Electron, Python, Go, Java... — chung bo qua system proxy,
    /// chi doc bien moi truong HTTP(S)_PROXY hoac can co proxy rieng).
    /// </summary>
    public static class AppLauncherService
    {
        public static int LaunchWithProxy(string exePath, string arguments, int proxyPort, string caPemPath)
        {
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            {
                throw new FileNotFoundException("Khong tim thay file ung dung: " + exePath);
            }

            string appDir = Path.GetDirectoryName(exePath) ?? "";
            string appName = Path.GetFileNameWithoutExtension(exePath);

            // 1. Dong cac ban app cu dang chay truoc khi khoi dong ban moi qua proxy.
            // Ly do cuc ky quan trong: Cac app Electron nhu DeepSeek Harness, VS Code, Discord... co co che
            // Single-Instance Lock (app.requestSingleInstanceLock). Neu co ban cu dang chay ma khong co proxy,
            // tien trinh moi se chi gui lenh focus cho ban cu roi TU DONG THOAT, khien proxy khong the bat duoc!
            try
            {
                foreach (var oldProc in Process.GetProcessesByName(appName))
                {
                    try
                    {
                        oldProc.Kill();
                        oldProc.WaitForExit(3000);
                    }
                    catch { }
                }
            }
            catch { }

            string proxyUrl = $"http://127.0.0.1:{proxyPort}";
            string preloadPath = EnsureNodePreloadScript(proxyPort);

            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = arguments ?? "",
                WorkingDirectory = appDir,
                UseShellExecute = false // bat buoc de EnvironmentVariables co tac dung
            };

            // Phat hien app Electron / Chromium qua asar, pack file, thu muc resources hoac ten trinh duyet
            string resDir = Path.Combine(appDir, "resources");
            string exeName = (appName ?? "").ToLowerInvariant();
            string[] knownBrowsers = { "chrome", "msedge", "brave", "vivaldi", "opera", "chromium", "yandex", "arc" };
            bool isChromiumApp =
                File.Exists(Path.Combine(resDir, "app.asar")) ||
                Directory.Exists(Path.Combine(resDir, "app")) ||
                File.Exists(Path.Combine(resDir, "default_app.asar")) ||
                File.Exists(Path.Combine(appDir, "chrome_100_percent.pak")) ||
                File.Exists(Path.Combine(appDir, "resources.pak")) ||
                File.Exists(Path.Combine(appDir, "v8_context_snapshot.bin")) ||
                File.Exists(Path.Combine(appDir, "ffmpeg.dll")) ||
                File.Exists(Path.Combine(appDir, "d3dcompiler_47.dll")) ||
                knownBrowsers.Contains(exeName);

            if (isChromiumApp)
            {
                // Cac co bat buoc cho Chromium/Electron de bat tat ca request qua proxy.
                // BAT BUOC bypass localhost / 127.0.0.1 trong proxy-bypass-list:
                // Cac ung dung Electron (nhu DeepSeek Harness, VS Code...) su dung WebSocket noi bo (ws://127.0.0.1:port)
                // de giao tiep giua Renderer UI va Backend Host. Neu khong bypass localhost, Chromium se gui WebSocket noi bo
                // qua proxy khien giao dien bi treo o man hinh loading mai mai!
                var flags = new List<string>
                {
                    $"--proxy-server={proxyUrl}",
                    "--proxy-bypass-list=\"localhost;127.0.0.1;::1;<local>\"",
                    "--ignore-certificate-errors",
                    "--ignore-ssl-errors",
                    "--allow-insecure-localhost",
                    "--test-type",
                    "--disable-features=ChromeRootStoreUsedForDirectTrust,EncryptedClientHello"
                };

                string flagString = string.Join(" ", flags);
                psi.Arguments = string.IsNullOrWhiteSpace(psi.Arguments) ? flagString : psi.Arguments + " " + flagString;
            }

            var env = psi.EnvironmentVariables;

            // 1. Bien moi truong proxy tieu chuan
            foreach (var k in new[] { "HTTP_PROXY", "http_proxy", "HTTPS_PROXY", "https_proxy", "ALL_PROXY", "all_proxy" })
            {
                env[k] = proxyUrl;
            }
            // Bypass localhost de bao ve cac ket noi IPC noi bo (WebSocket ws://127.0.0.1:port)
            foreach (var k in new[] { "NO_PROXY", "no_proxy" })
            {
                env[k] = "localhost,127.0.0.1,::1";
            }

            // 2. Node.js va Electron (Node mode / worker / child process / host-process)
            // Node >= 22.12 / 24 ho tro --use-env-proxy de bat fetch / undici doc HTTP_PROXY.
            // Ket hop voi script preload de dam bao 100% ca fetch va https.request deu di qua proxy.
            string preloadArg = !string.IsNullOrEmpty(preloadPath) ? $"--require \"{preloadPath.Replace('\\', '/')}\"" : "";
            string baseNodeOptions = $"--no-warnings --use-env-proxy {preloadArg}".Trim();

            if (env.ContainsKey("NODE_OPTIONS"))
            {
                string existing = env["NODE_OPTIONS"] ?? "";
                if (!existing.Contains("--use-env-proxy")) existing += " --use-env-proxy";
                if (!existing.Contains("--no-warnings")) existing += " --no-warnings";
                if (!string.IsNullOrEmpty(preloadArg) && !existing.Contains("proxy-preload.cjs")) existing += " " + preloadArg;
                env["NODE_OPTIONS"] = existing.Trim();
            }
            else
            {
                env["NODE_OPTIONS"] = baseNodeOptions;
            }

            env["NODE_USE_ENV_PROXY"] = "1";
            env["NODE_EXTRA_CA_CERTS"] = caPemPath;
            // Bat buoc de Node / Undici khong tu choi cert MITM cua proxy
            env["NODE_TLS_REJECT_UNAUTHORIZED"] = "0";

            // 3. Python (requests, httpx, urllib3, aiohttp, pip) & OpenSSL & cURL
            env["SSL_CERT_FILE"] = caPemPath;
            env["SSL_CERT_DIR"] = Path.GetDirectoryName(caPemPath) ?? "";
            env["REQUESTS_CA_BUNDLE"] = caPemPath;
            env["CURL_CA_BUNDLE"] = caPemPath;
            env["PIP_CERT"] = caPemPath;
            env["PYTHONHTTPSVERIFY"] = "0";

            // 4. Git
            env["GIT_SSL_CAINFO"] = caPemPath;
            env["GIT_SSL_NO_VERIFY"] = "true";

            // 5. Java / JVM
            env["_JAVA_OPTIONS"] = $"-Dhttp.proxyHost=127.0.0.1 -Dhttp.proxyPort={proxyPort} -Dhttps.proxyHost=127.0.0.1 -Dhttps.proxyPort={proxyPort} -Dhttp.nonProxyHosts=\"localhost|127.0.0.1|::1\"";

            // 6. .NET / SocketsHttpHandler
            env["DOTNET_SYSTEM_NET_HTTP_USESOCKETSHTTPHANDLER"] = "1";

            // 7. Plugin "billion-context" (cua DeepSeek Harness / dsh va cac agent tuong tu).
            // Plugin nay chan request model/chat roi forward qua mot tien trinh "lane" rieng.
            // Lane do khong dung HTTP_PROXY fallback ma chi doc BILI_UPSTREAM_PROXY (bien egress
            // uu tien cao nhat cua plugin). Thieu no, request chat di thang ra nha cung cap nen
            // proxy chi bat duoc request khoi dong, khong bat duoc luc chat.
            env["BILI_UPSTREAM_PROXY"] = proxyUrl;

            // 8. ZCode (IDE cua Z.ai): main process spawn cac utility process (agent host) voi
            // moi truong da loc theo allowlist, nen HTTP_PROXY bi loai bo. Agent chi doc proxy
            // egress rieng ZCODE_HTTP_PROXY / ZCODE_NO_PROXY cho request model (chat). Thieu no,
            // chat di thang ra endpoint va proxy khong bat duoc.
            env["ZCODE_HTTP_PROXY"] = proxyUrl;
            env["ZCODE_NO_PROXY"] = "localhost,127.0.0.1,::1";

            using var p = Process.Start(psi);
            return p?.Id ?? 0;
        }

        /// <summary>
        /// Tao script preload CommonJS cho Node.js de ep undici (fetch) va https.request di qua proxy
        /// </summary>
        private static string EnsureNodePreloadScript(int proxyPort)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HTTPRequestIT");
                Directory.CreateDirectory(dir);
                string scriptPath = Path.Combine(dir, "proxy-preload.cjs");

                string content = @"// HTTPRequestIT Node.js Proxy Preload Agent
(function () {
  try {
    const proxyUrl = process.env.HTTP_PROXY || process.env.HTTPS_PROXY || 'http://127.0.0.1:" + proxyPort + @"';
    if (!proxyUrl) return;

    function isLoopback(hostname) {
      if (!hostname) return false;
      const h = hostname.toLowerCase();
      return h === 'localhost' || h === '127.0.0.1' || h === '::1' || h.startsWith('127.') || h === '0.0.0.0';
    }

    // 1. Configure Undici EnvHttpProxyAgent if available (respects HTTP_PROXY, HTTPS_PROXY, and NO_PROXY)
    try {
      let undici;
      try { undici = require('undici'); } catch (_) {}
      if (!undici) {
        try { undici = require('internal/deps/undici/undici'); } catch (_) {}
      }
      if (undici && typeof undici.setGlobalDispatcher === 'function') {
        if (typeof undici.EnvHttpProxyAgent === 'function') {
          undici.setGlobalDispatcher(new undici.EnvHttpProxyAgent());
        }
      }
    } catch (_) {}

    // 2. Intercept Node.js built-in https module
    const https = require('https');
    const url = require('url');
    const net = require('net');
    const tls = require('tls');

    const parsedProxy = new url.URL(proxyUrl);
    const proxyHost = parsedProxy.hostname;
    const proxyPort = parseInt(parsedProxy.port || '" + proxyPort + @"', 10);

    class ProxyTunnelingAgent extends https.Agent {
      createConnection(options, callback) {
        const targetHost = options.host || options.hostname;
        const targetPort = options.port || 443;

        // Ket noi den localhost / loopback luon di truc tiep (khong qua proxy)
        if (isLoopback(targetHost)) {
          const socket = net.connect({ host: targetHost, port: targetPort }, () => {
            const tlsSocket = tls.connect({
              socket,
              servername: targetHost,
              rejectUnauthorized: false
            }, () => {
              callback(null, tlsSocket);
            });
            tlsSocket.on('error', (err) => callback(err));
          });
          socket.on('error', (err) => callback(err));
          return socket;
        }

        const socket = net.connect({ host: proxyHost, port: proxyPort }, () => {
          const connectMsg = `CONNECT ${targetHost}:${targetPort} HTTP/1.1\r\nHost: ${targetHost}:${targetPort}\r\nProxy-Connection: Keep-Alive\r\n\r\n`;
          socket.write(connectMsg);
        });

        let buffer = '';
        const onData = (chunk) => {
          buffer += chunk.toString('latin1');
          if (buffer.indexOf('\r\n\r\n') !== -1) {
            socket.removeListener('data', onData);
            const statusLine = buffer.split('\r\n')[0];
            if (statusLine.indexOf('200') !== -1) {
              const tlsSocket = tls.connect({
                socket,
                servername: targetHost,
                rejectUnauthorized: false
              }, () => {
                callback(null, tlsSocket);
              });
              tlsSocket.on('error', (err) => callback(err));
            } else {
              socket.destroy();
              callback(new Error(`Proxy CONNECT failed: ${statusLine}`));
            }
          }
        };

        socket.on('data', onData);
        socket.on('error', (err) => callback(err));
      }
    }

    const defaultAgent = new ProxyTunnelingAgent({ keepAlive: true, rejectUnauthorized: false });
    const origRequest = https.request;
    https.request = function (options, callback) {
      if (typeof options === 'string') {
        try { options = url.parse(options); } catch (_) {}
      }
      if (options && typeof options === 'object') {
        const destHost = options.host || options.hostname || '';
        if (!isLoopback(destHost) && destHost !== proxyHost && !options.agent) {
          options.agent = defaultAgent;
        }
      }
      return origRequest.call(https, options, callback);
    };

    const origGet = https.get;
    https.get = function (options, callback) {
      const req = https.request(options, callback);
      req.end();
      return req;
    };
  } catch (_) {}
})();";

                File.WriteAllText(scriptPath, content, System.Text.Encoding.UTF8);
                return scriptPath;
            }
            catch
            {
                return "";
            }
        }
    }
}
