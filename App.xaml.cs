using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using HTTPRequestIT.Services;

namespace HTTPRequestIT
{
    public partial class App : Application
    {
        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);

        private static bool IsCliMode(string[] args) =>
            args.Any(a => a == "--lcu-status" || a == "--lcu-get" || a == "--lcu-call" || a == "--lcu-all" || a == "--lcu-events" || a == "--lcu-stream" || a == "--help" || a == "-h");

        protected override async void OnStartup(StartupEventArgs e)
        {
            if (IsCliMode(e.Args))
            {
                // Headless agent mode: write JSON to the parent console, touch nothing (no proxy, no window).
                AttachConsole(-1);
                var stdOut = new System.IO.StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true };
                Console.SetOut(stdOut);
                Console.SetError(stdOut);
                Console.OutputEncoding = Encoding.UTF8;
                int code;
                try { code = await LcuCli.RunAsync(e.Args); }
                catch (Exception ex)
                {
                    Console.WriteLine("{\"ok\":false,\"error\":\"" + ex.Message.Replace("\"", "'") + "\"}");
                    code = 1;
                }
                Shutdown(code);
                return;
            }

            base.OnStartup(e);

            // Clean up any stale proxy left over from a previous unexpected crash or kill
            SystemProxyManager.CleanStaleProxyOnStartup(8888);

            AppDomain.CurrentDomain.ProcessExit += (s, args) => SystemProxyManager.ForceDisableProxy();
            DispatcherUnhandledException += (s, args) => SystemProxyManager.ForceDisableProxy();

            new MainWindow().Show();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            SystemProxyManager.ForceDisableProxy();
            base.OnExit(e);
        }
    }
}
