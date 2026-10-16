using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace HTTPRequestIT.Services
{
    public static class SystemProxyManager
    {
        [DllImport("wininet.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool InternetSetOption(IntPtr hInternet, int dwOption, IntPtr lpBuffer, int dwBufferLength);

        private const int INTERNET_OPTION_SETTINGS_CHANGED = 39;
        private const int INTERNET_OPTION_REFRESH = 37;
        private const int INTERNET_OPTION_PER_CONNECTION_OPTION = 75;

        private const int INTERNET_PER_CONN_FLAGS = 1;
        private const int PROXY_TYPE_DIRECT = 0x00000001;
        private const int PROXY_TYPE_AUTO_DETECT = 0x00000008;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct INTERNET_PER_CONN_OPTION_LIST
        {
            public int dwSize;
            public IntPtr pszConnection;
            public int dwOptionCount;
            public int dwOptionError;
            public IntPtr pOptions;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct INTERNET_PER_CONN_OPTION
        {
            public int dwOption;
            public ValueUnion Value;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct ValueUnion
        {
            [FieldOffset(0)]
            public int dwValue;
            [FieldOffset(0)]
            public IntPtr pszValue;
            [FieldOffset(0)]
            public System.Runtime.InteropServices.ComTypes.FILETIME ftValue;
        }

        /// <summary>
        /// Forcefully removes system proxy from Windows Registry, binary connection caches, and WinINet API.
        /// </summary>
        public static void ForceDisableProxy()
        {
            // 1. Windows Registry: Reset ProxyEnable and clear stale proxy settings
            try
            {
                using var rootKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", true);
                if (rootKey != null)
                {
                    rootKey.SetValue("ProxyEnable", 0, RegistryValueKind.DWord);

                    var s = rootKey.GetValue("ProxyServer") as string;
                    if (!string.IsNullOrEmpty(s) && (s.Contains("8888") || s.Contains("127.0.0.1")))
                    {
                        rootKey.DeleteValue("ProxyServer", false);
                    }

                    var o = rootKey.GetValue("ProxyOverride") as string;
                    if (!string.IsNullOrEmpty(o) && o.Contains("<-loopback>"))
                    {
                        rootKey.DeleteValue("ProxyOverride", false);
                    }

                    // 2. Binary Connections Cache (DefaultConnectionSettings, SavedLegacySettings, VPNs)
                    using var connKey = rootKey.OpenSubKey("Connections", true);
                    if (connKey != null)
                    {
                        foreach (var connName in connKey.GetValueNames())
                        {
                            if (connKey.GetValue(connName) is byte[] bytes && bytes.Length > 8)
                            {
                                // Byte 8 is the flags byte in DefaultConnectionSettings
                                if ((bytes[8] & 0x02) != 0) // If PROXY flag (0x02) is active
                                {
                                    bytes[8] = (byte)(bytes[8] & ~0x02); // Turn off proxy flag
                                    bytes[8] = (byte)(bytes[8] | 0x01);  // Ensure DIRECT flag is on
                                    connKey.SetValue(connName, bytes, RegistryValueKind.Binary);
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Registry proxy cleanup error: {ex.Message}");
            }

            // 3. WinINet API: Set per-connection flags to DIRECT | AUTO_DETECT
            try
            {
                ApplyWinInetDirect();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"WinINet direct option error: {ex.Message}");
            }

            // 4. Notify Windows system and all running browsers/apps of setting changes
            try
            {
                InternetSetOption(IntPtr.Zero, INTERNET_OPTION_SETTINGS_CHANGED, IntPtr.Zero, 0);
                InternetSetOption(IntPtr.Zero, INTERNET_OPTION_REFRESH, IntPtr.Zero, 0);
            }
            catch { }
        }

        /// <summary>
        /// Checks if a stale proxy (e.g. from a crashed previous run) is still active on startup and clears it.
        /// </summary>
        public static void CleanStaleProxyOnStartup(int proxyPort = 8888)
        {
            try
            {
                using var rootKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", false);
                if (rootKey != null)
                {
                    int proxyEnable = (int)(rootKey.GetValue("ProxyEnable", 0) ?? 0);
                    string? server = rootKey.GetValue("ProxyServer") as string;

                    if (proxyEnable == 1 && !string.IsNullOrEmpty(server) && (server.Contains(proxyPort.ToString()) || server.Contains("127.0.0.1")))
                    {
                        Debug.WriteLine("Detected stale proxy from previous session. Cleaning up...");
                        ForceDisableProxy();
                    }
                }
            }
            catch { }
        }

        private static void ApplyWinInetDirect()
        {
            var option = new INTERNET_PER_CONN_OPTION
            {
                dwOption = INTERNET_PER_CONN_FLAGS,
                Value = new ValueUnion { dwValue = PROXY_TYPE_DIRECT | PROXY_TYPE_AUTO_DETECT }
            };

            int optSize = Marshal.SizeOf(typeof(INTERNET_PER_CONN_OPTION));
            IntPtr pOptions = Marshal.AllocCoTaskMem(optSize);
            try
            {
                Marshal.StructureToPtr(option, pOptions, false);

                var list = new INTERNET_PER_CONN_OPTION_LIST
                {
                    dwSize = Marshal.SizeOf(typeof(INTERNET_PER_CONN_OPTION_LIST)),
                    pszConnection = IntPtr.Zero, // Default LAN connection
                    dwOptionCount = 1,
                    dwOptionError = 0,
                    pOptions = pOptions
                };

                int listSize = Marshal.SizeOf(list);
                IntPtr pList = Marshal.AllocCoTaskMem(listSize);
                try
                {
                    Marshal.StructureToPtr(list, pList, false);
                    InternetSetOption(IntPtr.Zero, INTERNET_OPTION_PER_CONNECTION_OPTION, pList, listSize);
                }
                finally
                {
                    Marshal.FreeCoTaskMem(pList);
                }
            }
            finally
            {
                Marshal.FreeCoTaskMem(pOptions);
            }
        }
    }
}
