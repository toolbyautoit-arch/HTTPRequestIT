using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using HTTPRequestIT.Models;
using HTTPRequestIT.Services;

namespace HTTPRequestIT
{
    // Headless CLI for AI agents: same LCU engine as the GUI, JSON on stdout, no proxy touched.
    public static class LcuCli
    {
        private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = false };

        public static async Task<int> RunAsync(string[] args)
        {
            string cmd = args.FirstOrDefault(a => a.StartsWith("--") || a == "-h") ?? "--help";
            try
            {
                return cmd switch
                {
                    "--lcu-status" => Status(),
                    "--lcu-get" => await Call("GET", Positional(args, 0) ?? "/", null),
                    "--lcu-call" => await Call(
                        Positional(args, 0)?.ToUpperInvariant() ?? "GET",
                        Positional(args, 1) ?? "/",
                        Positional(args, 2)),
                    "--lcu-all" => await All(args),
                    "--lcu-events" => await Events(Option(args, "--filter") ?? ""),
                    "--lcu-stream" => await Stream(OptionInt(args, "--seconds", 30), Option(args, "--filter") ?? ""),
                    "--help" or "-h" => Help(),
                    _ => UsageError($"Unknown command '{cmd}'. See --help."),
                };
            }
            catch (Exception ex)
            {
                Print(new { ok = false, error = ex.Message });
                return 1;
            }
        }

        private static int Status()
        {
            var s = new LcuService().GetStatus();
            Print(new { ok = true, connected = s.Connected, port = s.Port, lockfilePath = s.LockfilePath, errorMessage = s.ErrorMessage });
            return s.Connected ? 0 : 1;
        }

        private static async Task<int> Call(string method, string path, string? body)
        {
            var svc = new LcuService();
            ReplayResponse r = await svc.SendAsync(method, path, body ?? "");
            bool ok = string.IsNullOrEmpty(r.ErrorMessage);
            Print(new
            {
                ok,
                method,
                path,
                statusCode = r.StatusCode,
                durationMs = r.DurationMs,
                contentType = r.ContentType,
                body = BodyOrRaw(r.Body),
                error = r.ErrorMessage,
            });
            return ok ? 0 : 1;
        }

        private static async Task<int> All(string[] args)
        {
            var paths = new List<string>();
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i] == "--seconds" || args[i] == "--filter" || args[i] == "--body") { i++; continue; }
                if (args[i].StartsWith("--")) continue;
                paths.Add(args[i]);
            }
            if (paths.Count < 2) return UsageError("--lcu-all needs METHOD + at least one path. See --help.");
            string method = paths[0].ToUpperInvariant();
            string? body = Option(args, "--body");
            var targets = paths.Skip(1).Take(20).ToList(); // cap: tránh treo agent khi list dài
            var svc = new LcuService();
            var results = new List<object>();
            bool allOk = true;
            foreach (var p in targets)
            {
                ReplayResponse r = await svc.SendAsync(method, p, body ?? "");
                bool ok = string.IsNullOrEmpty(r.ErrorMessage);
                allOk &= ok;
                results.Add(new
                {
                    ok, method, path = p, statusCode = r.StatusCode, durationMs = r.DurationMs,
                    contentType = r.ContentType, body = BodyOrRaw(r.Body), error = r.ErrorMessage,
                });
            }
            Print(new { ok = allOk, count = results.Count, results });
            return allOk ? 0 : 1;
        }

        private static async Task<int> Events(string filter)
        {
            string json;
            try { json = await new LcuService().GetHelpJsonAsync(); }
            catch (Exception ex) { Print(new { ok = false, error = ex.Message }); return 1; }
            var list = new List<object>();
            try
            {
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("events", out var ev))
                {
                    foreach (var prop in ev.EnumerateObject())
                    {
                        if (!string.IsNullOrEmpty(filter) && !prop.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
                        list.Add(new
                        {
                            name = prop.Name,
                            description = prop.Value.ValueKind == JsonValueKind.String ? (prop.Value.GetString() ?? "") : prop.Value.GetRawText(),
                        });
                    }
                }
            }
            catch (Exception ex) { Print(new { ok = false, error = "Parse /help failed: " + ex.Message }); return 1; }
            Print(new { ok = true, count = list.Count, events = list });
            return 0;
        }

        private static async Task<int> Stream(int seconds, string filter)        {
            seconds = Math.Clamp(seconds, 1, 300);
            var svc = new LcuService();
            string err = svc.StartEventStream();
            if (!string.IsNullOrEmpty(err)) { Print(new { ok = false, error = err }); return 1; }
            var done = new TaskCompletionSource();
            svc.LcuEventReceived += req =>
            {
                string uri = req.Path;
                if (!string.IsNullOrEmpty(filter) && !uri.Contains(filter, StringComparison.OrdinalIgnoreCase)) return;
                string eventType = req.ResponseHeaders.TryGetValue("X-LCU-Event", out var et) ? et : "";
                Print(new { time = req.Timestamp.ToString("o"), uri, eventType, data = BodyOrRaw(req.ResponseBody) });
            };
            _ = Task.Delay(TimeSpan.FromSeconds(seconds)).ContinueWith(_ => done.TrySetResult());
            await done.Task;
            svc.StopEventStream();
            return 0;
        }

        private static int Help()
        {
            Console.WriteLine("HTTPRequestIT CLI — query League Client (LCU) without the GUI. Never touches system proxy.");
            Console.WriteLine("Usage: HTTPRequestIT.exe <command> [options]");
            Console.WriteLine("  --lcu-status                          JSON: is LoL running, port, lockfile path");
            Console.WriteLine("  --lcu-get <path>                      GET an LCU endpoint, print JSON envelope");
            Console.WriteLine("  --lcu-call <METHOD> <path> [body]     Call an LCU endpoint, any METHOD (GET/POST/PUT/PATCH/DELETE/HEAD/OPTIONS), body is raw JSON");
            Console.WriteLine("  --lcu-all <METHOD> <path...> [--body json]  Batch: same METHOD over many paths (max 20), one JSON array out");
            Console.WriteLine("  --lcu-events [--filter sub]           List LCU websocket event names from /help (918 total)");
            Console.WriteLine("  --lcu-stream [--seconds N] [--filter sub]  Live LCU events as JSON lines (default 30s, max 300s)");
            Console.WriteLine("Examples:");
            Console.WriteLine("  HTTPRequestIT.exe --lcu-get /lol-summoner/v1/current-summoner");
            Console.WriteLine("  HTTPRequestIT.exe --lcu-call DELETE /lol-lobby/v2/lobby  (mutating: only when intended!)");
            Console.WriteLine("  HTTPRequestIT.exe --lcu-all GET /lol-summoner/v1/current-summoner /lol-gameflow/v1/session");
            Console.WriteLine("  HTTPRequestIT.exe --lcu-events --filter champ-select");
            Console.WriteLine("  HTTPRequestIT.exe --lcu-stream --seconds 20 --filter champ-select");
            return 0;
        }

        private static int UsageError(string msg) { Print(new { ok = false, error = msg }); return 2; }

        private static void Print(object o) => Console.WriteLine(JsonSerializer.Serialize(o, JsonOpts));

        private static object BodyOrRaw(string body)
        {
            try { return JsonNode.Parse(body) ?? (object)body; }
            catch { return body; }
        }

        private static string? Positional(string[] args, int index)
        {
            var list = new List<string>();
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i] == "--seconds" || args[i] == "--filter" || args[i] == "--body") { i++; continue; }
                if (args[i].StartsWith("--")) continue;
                list.Add(args[i]);
            }
            return index < list.Count ? list[index] : null;
        }

        private static string? Option(string[] args, string name)
        {
            int i = Array.IndexOf(args, name);
            return (i >= 0 && i + 1 < args.Length) ? args[i + 1] : null;
        }

        private static int OptionInt(string[] args, string name, int def)
            => int.TryParse(Option(args, name), out int v) ? v : def;
    }
}
