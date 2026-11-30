/*
 * ConsoleWindow.cs  --  the supervised bridge's own console window (2026-11-26)
 *
 * run-pendant.ps1 starts the bridge in a classic console window (conhost, not
 * Windows Terminal) with "--supervised <logdir>". The window shows the pendant.conf
 * summary, then minimizes itself to the taskbar; click it there to see the settings
 * and events again. Everything written to the console is also written to
 * <logdir>\bridge.log / bridge.err.log, which run-pendant.ps1 appends to
 * bridge-history.log when the run ends.
 *
 * The window's close button is removed: closing it would kill the bridge in the
 * middle of a KMotionServer call (see bridge-control.ps1 Stop). Ctrl+C in the window
 * still stops it cleanly, and the supervisor relaunches it.
 */

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace iMachKflop
{
    static class ConsoleWindow
    {
        public const int MinimizeAfterMs = 8000;   // long enough to read the settings

        [DllImport("kernel32.dll")] static extern IntPtr GetConsoleWindow();
        [DllImport("user32.dll")]   static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")]   static extern IntPtr GetSystemMenu(IntPtr hWnd, bool bRevert);
        [DllImport("user32.dll")]   static extern bool DeleteMenu(IntPtr hMenu, uint uPosition, uint uFlags);
        const int  SW_SHOWMINNOACTIVE = 7;
        const uint SC_CLOSE = 0xF060, MF_BYCOMMAND = 0x0;

        // Tee the console to the log files, set the title, remove Close, and minimize
        // the window after MinimizeAfterMs. Never throws: the bridge must run regardless.
        public static void SetUpSupervised(string logDir)
        {
            try
            {
                Directory.CreateDirectory(logDir);
                Console.SetOut(new TeeWriter(Console.Out, Path.Combine(logDir, "bridge.log")));
                Console.SetError(new TeeWriter(Console.Error, Path.Combine(logDir, "bridge.err.log")));
                // An unhandled exception is printed by the runtime straight to the stderr
                // handle, past Console.Error -- log it ourselves so the reason survives.
                AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                {
                    try { Console.Error.WriteLine("Unhandled exception: " + e.ExceptionObject); } catch { }
                };
            }
            catch (Exception ex) { Console.WriteLine("Log files unavailable: " + ex.Message); }

            try
            {
                Console.Title = "Pendant bridge";
                IntPtr hwnd = GetConsoleWindow();
                if (hwnd == IntPtr.Zero) return;
                DeleteMenu(GetSystemMenu(hwnd, false), SC_CLOSE, MF_BYCOMMAND);
                new Thread(() =>
                {
                    Thread.Sleep(MinimizeAfterMs);
                    ShowWindow(hwnd, SW_SHOWMINNOACTIVE);
                }) { IsBackground = true, Name = "MinimizeConsole" }.Start();
            }
            catch { }
        }

        // Writes to the console and to a log file (shared, flushed every write).
        sealed class TeeWriter : TextWriter
        {
            readonly TextWriter _console;
            readonly StreamWriter _file;
            readonly object _lock = new object();

            public TeeWriter(TextWriter console, string path)
            {
                _console = console;
                var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                _file = new StreamWriter(fs, new UTF8Encoding(false)) { AutoFlush = true };
            }

            public override Encoding Encoding => _console.Encoding;

            public override void Write(char value)
            {
                lock (_lock) { _console.Write(value); try { _file.Write(value); } catch { } }
            }
            public override void Write(string value)
            {
                lock (_lock) { _console.Write(value); try { _file.Write(value); } catch { } }
            }
            public override void WriteLine(string value)
            {
                lock (_lock) { _console.WriteLine(value); try { _file.WriteLine(value); } catch { } }
            }
            public override void Flush()
            {
                lock (_lock) { _console.Flush(); try { _file.Flush(); } catch { } }
            }
        }
    }
}
