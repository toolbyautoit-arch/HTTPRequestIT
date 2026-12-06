using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using HTTPRequestIT.Services;

namespace HTTPRequestIT
{
    public partial class App : Application
    {
        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        private const int SW_RESTORE = 9;

        private static Mutex? _singleInstanceMutex;

        private static bool IsCliMode(string[] args) =>
            args.Any(a => a == "--lcu-status" || a == "--lcu-get" || a == "--lcu-call" || a == "--lcu-all" || a == "--lcu-events" || a == "--lcu-stream" || a == "--help" || a == "-h");

        /// <summary>
        /// Chi cho phep 1 ban GUI chay cung luc: ban 2 khong duoc khoi tao vi se xung dot
        /// WebView2 user-data (khoa cheo lam UI treo/hong) va cong proxy 8888.
        /// </summary>
        private bool EnsureSingleInstance()
        {
            _singleInstanceMutex = new Mutex(true, @"Local\HTTPRequestIT_SingleInstance", out bool createdNew);
            if (createdNew) return true;

            var existing = System.Diagnostics.Process.GetProcessesByName("HTTPRequestIT")
                .FirstOrDefault(p => p.Id != Environment.ProcessId && p.MainWindowHandle != IntPtr.Zero);
            if (existing != null)
            {
                ShowWindow(existing.MainWindowHandle, SW_RESTORE);
                SetForegroundWindow(existing.MainWindowHandle);
            }
            MessageBox.Show(
                "HTTPRequestIT đang chạy rồi — chỉ nên mở MỘT bản.\n\nMở 2 bản sẽ xung đột cổng 8888 và WebView2, làm mất capture. Hãy dùng cửa sổ đang mở (vừa được đưa ra trước).",
                "HTTPRequestIT", MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        }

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

            if (!EnsureSingleInstance())
            {
                Shutdown(0);
                return;
            }

            base.OnStartup(e);

            // Clean up any stale proxy left over from a previous unexpected crash or kill
            SystemProxyManager.CleanStaleProxyOnStartup(8888);

            AppDomain.CurrentDomain.ProcessExit += (s, args) => SystemProxyManager.ForceDisableProxy();
            DispatcherUnhandledException += (s, args) => SystemProxyManager.ForceDisableProxy();

            ShutdownMode = ShutdownMode.OnMainWindowClose;
            var win = new MainWindow();
            this.MainWindow = win;
            win.WindowState = WindowState.Normal;
            win.Show();
            win.Activate();
            win.Topmost = true;
            win.Topmost = false;
            win.Focus();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            SystemProxyManager.ForceDisableProxy();
            base.OnExit(e);
        }
    }
}
