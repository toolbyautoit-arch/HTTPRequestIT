using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using HTTPRequestIT.Models;

namespace HTTPRequestIT.Services
{
    public class ProcessService
    {
        [DllImport("kernel32.dll", SetLastError = true, CallingConvention = CallingConvention.Winapi)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWow64Process([In] IntPtr processHandle, [Out, MarshalAs(UnmanagedType.Bool)] out bool wow64Process);

        public List<ProcessItem> GetRunningProcesses()
        {
            var result = new List<ProcessItem>();
            int currentPid = Environment.ProcessId;

            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id <= 4 || p.Id == currentPid) continue;

                    string name = p.ProcessName;
                    string title = "";
                    string exePath = "";
                    bool is64Bit = Environment.Is64BitOperatingSystem;

                    try { title = p.MainWindowTitle; } catch { }
                    try { exePath = p.MainModule?.FileName ?? ""; } catch { }

                    try
                    {
                        if (Environment.Is64BitOperatingSystem)
                        {
                            if (IsWow64Process(p.Handle, out bool isWow64))
                            {
                                is64Bit = !isWow64;
                            }
                        }
                        else
                        {
                            is64Bit = false;
                        }
                    }
                    catch
                    {
                        // Access denied on some system processes
                    }

                    result.Add(new ProcessItem
                    {
                        Id = p.Id,
                        Name = name,
                        Title = title,
                        ExePath = exePath,
                        Is64Bit = is64Bit
                    });
                }
                catch
                {
                    // Ignore inaccessible processes
                }
                finally
                {
                    p.Dispose();
                }
            }

            // Put processes with window title first, then sort alphabetically by name
            return result
                .OrderByDescending(x => !string.IsNullOrWhiteSpace(x.Title))
                .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }
}
