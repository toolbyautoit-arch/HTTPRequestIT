# AGENTS.md — HTTPRequestIT for AI Agents

HTTPRequestIT inspects Windows app HTTP traffic. It has a **WPF GUI** and a **headless CLI** (same binary).
As an agent, prefer the **CLI**: it prints machine-readable JSON and never touches system proxy.

## Key architecture fact (read first)

Two independent capture paths exist. Pick the right one:

1. **System-proxy capture** (Titanium.Web.Proxy, port 8888, `Services/ProxyService.cs`): only sees apps that
   respect the Windows system proxy (browsers, most desktop apps). Filterable by PID/process name in GUI.
2. **Launch-with-forced-proxy** (`Services/AppLauncherService.cs`, GUI button "Chạy App Qua Proxy"): starts any
   .exe with `HTTP(S)_PROXY` env, `NODE_USE_ENV_PROXY=1`, `NODE_EXTRA_CA_CERTS` (exported root CA PEM) and — for
   Electron apps (auto-detected via `resources\app.asar`) — `--proxy-server`. Use this for apps that ignore the
   system proxy: Node.js workers (e.g. Qoder agent), AI agent CLIs. Requires capture to be running.
3. **LCU direct mode** (`Services/LcuService.cs`): League of Legends traffic **never goes through the system
   proxy** (CEF bypasses localhost proxy, cert pinning, QUIC). Instead, read the local LCU REST + websocket API
   directly via the client's `lockfile`. This is the only way to see LoL traffic. CLI commands below use this.

## CLI (headless, agent-friendly)

```powershell
HTTPRequestIT.exe --lcu-status
HTTPRequestIT.exe --lcu-get <path>
HTTPRequestIT.exe --lcu-call <METHOD> <path> [body-json]
HTTPRequestIT.exe --lcu-all <METHOD> <path...> [--body json]
HTTPRequestIT.exe --lcu-events [--filter <substring>]
HTTPRequestIT.exe --lcu-stream [--seconds N] [--filter <substring>]
HTTPRequestIT.exe --help
```

- `--lcu-status` → `{"ok","connected","port","lockfilePath","errorMessage"}`. Exit 1 if LoL not running.
- `--lcu-get` / `--lcu-call` → envelope `{"ok","method","path","statusCode","durationMs","contentType","body","error"}`.
  `body` is parsed JSON when the response is JSON, else a raw string. Any METHOD works
  (`GET/POST/PUT/PATCH/DELETE/HEAD/OPTIONS`); mutating verbs only act when the endpoint exists.
- `--lcu-all` → batch version of `--lcu-call`: same METHOD over up to 20 paths, one
  `{"ok","count","results":[...]}` out. `--body` applies to every call.
- `--lcu-events` → `{"ok","count","events":[{"name","description"}]}` from LCU `/help` (918 total).
  Event names are per-URI (`OnJsonApiEvent_lol-champ-select_v1_...`); filter to narrow.
- `--lcu-stream` → one JSON object per line: `{"time","uri","eventType","data"}`. Default 30s, max 300s.
  `eventType` is `Create|Update|Delete`. `data` is parsed JSON. Filter is a case-insensitive substring on `uri`.
- CLI never enables/disables proxy and shows no window. Safe to run anytime. Exit codes: 0 ok, 1 runtime error, 2 bad usage.

Examples:

```powershell
# Am I connected? Which port?
HTTPRequestIT.exe --lcu-status
# Who is logged in?
HTTPRequestIT.exe --lcu-get /lol-summoner/v1/current-summoner
# What event names exist for champ select?
HTTPRequestIT.exe --lcu-events --filter champ-select
# Snapshot two endpoints at once
HTTPRequestIT.exe --lcu-all GET /lol-summoner/v1/current-summoner /lol-gameflow/v1/session
# Live: what fires during champ select? (run while user picks/bans)
HTTPRequestIT.exe --lcu-stream --seconds 30 --filter champ-select
# Live: everything for 60s, save for analysis
HTTPRequestIT.exe --lcu-stream --seconds 60 > events.jsonl
```

## LCU essentials

- **Lockfile**: `<LoL install dir>\lockfile`, format `LeagueClient:<pid>:<port>:<password>:https`
  (e.g. `D:\Games\Riot Games\League of Legends\lockfile`). File is exclusively locked while LoL runs —
  open with `FileShare.ReadWrite`. Port/password change on every client restart.
- **Auth**: HTTPS Basic `riot:<password>`, self-signed cert (bypass validation), `https://127.0.0.1:<port>`.
  Never route LCU calls through a proxy (`UseProxy=false`), or they loop into HTTPRequestIT itself.
- **Events**: websocket `wss://127.0.0.1:<port>/` + `Authorization: Basic ...`, send `[5,"OnJsonApiEvent"]`,
  receive `[8,"OnJsonApiEvent",{"uri","eventType","data"}]`. Implemented in `LcuService.StartEventStream()`.
- **Verified endpoints** (tested live): `/lol-summoner/v1/current-summoner`, `/lol-gameflow/v1/session`,
  `/lol-champ-select/v1/session`. For anything else, **discover the URI from `--lcu-stream`** while the user
  performs the action in-client, then query it with `--lcu-get`. Do not guess/persist URIs across patches —
  Riot changes them.
- **Limits**: LCU covers local client state only (summoner, lobby, champ-select, gameflow, TFT client, chat
  presence). Remote Riot server traffic is invisible. Stream does not auto-reconnect after client restart
  (port changes) — re-run `--lcu-status` and start a new stream.

## GUI overview (for human handoffs)

- Tabs: Inspector (captured requests), API Composer (manual calls, `lcu:/path` routes to LCU), Mock Rules,
  SSL Cert (trust/remove Root CA, **Khôi phục mạng / reset proxy** button).
- LCU bar on top of Composer: connection badge, `Kiểm tra LCU`, quick buttons (Summoner/Gameflow/Champ Select),
  `▶ Bắt event live` toggle — same engine as `--lcu-stream`, events appear in Inspector as `EVENT` rows.
- Code entry points: `MainWindow.xaml.cs` (WebView2 bridge `command` → `PostToWebUI(action,…)`),
  `WebUI/app.js` (`sendBackend` / `handleBackendMessage`), `Services/` (`ProxyService`, `LcuService`,
  `ReplayService`, `SystemProxyManager`).

## Network safety

- The GUI sets a system proxy while capturing and removes it on exit/crash (`App.xaml.cs`, `SystemProxyManager`).
- If a human reports no internet after a crash: run Desktop file `Khoi-Phuc-Mang-HTTPRequestIT.bat` as admin
  (disables ProxyEnable, clears ProxyServer/Override, `netsh winhttp reset proxy`).
- CLI mode is proxy-safe by construction: it neither reads nor writes proxy settings.

## Analysis recipes

- "Which endpoint fires when X happens?": `--lcu-stream --seconds 30 --filter <keyword>` while the user does X,
  collect distinct `uri`s, then `--lcu-get` the interesting ones.
- "What changed between two game states?": capture two stream windows, diff the `uri`+`eventType` sets.
- "Inspect a payload": `--lcu-get <uri> | jq .body` (body is already parsed JSON in the envelope).
