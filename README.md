# HTTPRequestIT

**HTTPRequestIT** is a high-performance Windows HTTP/HTTPS traffic inspector, proxy interceptor, API composer, and League Client (LCU) debugger built with C# WPF (.NET 10), Microsoft WebView2, and Titanium.Web.Proxy.

---

## Key Features

- **System-Proxy Traffic Capture**: Captures HTTP/HTTPS traffic from browsers and desktop applications via local Titanium proxy (port 8888). Filterable by Process Name and PID.
- **LCU Direct Mode**: Intercepts and interacts with local League Client (LCU) REST and WebSocket APIs directly via lockfile authentication (bypassing CEF proxy isolation and cert pinning).
- **Postman-style API Composer**: Craft and replay HTTP requests with customized methods, headers, and payloads.
- **Mock Rule Engine**: Intercept requests matching URL patterns and return simulated status codes, custom response headers, bodies, or artificial delay.
- **Headless CLI for Agents**: Run automated LCU inspections and queries without UI overhead, outputting machine-readable JSON.
- **Modern Dark UI**: Powered by WebView2 for a sleek, responsive interface.

---

## CLI Usage (Headless Agent Mode)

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

## Build & Run

### Prerequisites
- Windows 10/11
- .NET 10 SDK
- Microsoft Edge WebView2 Runtime

### Build from source
```powershell
dotnet build -c Release
```

The compiled binary and assets will be generated in `bin/Release/net10.0-windows/`.

---

## License
MIT
