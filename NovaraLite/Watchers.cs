using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace NovaLite
{
    /// <summary>Smart pause: opdager DIT input (Nova's egne tryk er "injected" og tæller ikke).</summary>
    internal static class InputWatcher
    {
        private delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] private static extern IntPtr SetWindowsHookEx(int id, HookProc p, IntPtr mod, uint tid);
        [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr h, int c, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] private static extern int GetMessage(out MSG m, IntPtr h, uint a, uint b);
        [DllImport("user32.dll")] private static extern bool PeekMessage(out MSG m, IntPtr h, uint a, uint b, uint r);
        [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint t, uint m, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string n);
        [StructLayout(LayoutKind.Sequential)] private struct MSG { public IntPtr h; public uint m; public IntPtr w, l; public uint t; public int x, y; }

        private static readonly uint MyPid = (uint)Process.GetCurrentProcess().Id;
        private static long _last;
        private static Thread _thread;
        private static uint _tid;
        private static HookProc _kb, _ms;
        private static int _ax, _ay;
        private static bool _anchor;

        public static long LastRealTick => Interlocked.Read(ref _last);
        public static bool Running => _thread != null;

        public static void Start()
        {
            if (_thread != null) return;
            var ready = new ManualResetEvent(false);
            _thread = new Thread(() =>
            {
                _tid = GetCurrentThreadId();
                PeekMessage(out _, IntPtr.Zero, 0, 0, 0);
                _kb = Keyboard; _ms = Mouse;
                IntPtr mod = GetModuleHandle(null);
                IntPtr a = SetWindowsHookEx(13, _kb, mod, 0), b = SetWindowsHookEx(14, _ms, mod, 0);
                ready.Set();
                while (GetMessage(out _, IntPtr.Zero, 0, 0) > 0) { }
                UnhookWindowsHookEx(a);
                UnhookWindowsHookEx(b);
            }) { IsBackground = true };
            _thread.Start();
            ready.WaitOne(2000);
        }

        public static void Stop()
        {
            if (_thread == null) return;
            PostThreadMessage(_tid, 0x12, IntPtr.Zero, IntPtr.Zero);
            _thread = null;
            _anchor = false;
        }

        private static IntPtr Keyboard(int c, IntPtr w, IntPtr l)
        {
            if (c >= 0 && (Marshal.ReadInt32(l, 8) & 0x10) == 0) Mark();
            return CallNextHookEx(IntPtr.Zero, c, w, l);
        }

        private static IntPtr Mouse(int c, IntPtr w, IntPtr l)
        {
            if (c >= 0 && (Marshal.ReadInt32(l, 12) & 0x1) == 0)
            {
                if ((int)w == 0x200)
                {
                    int x = Marshal.ReadInt32(l, 0), y = Marshal.ReadInt32(l, 4);
                    if (!_anchor) { _ax = x; _ay = y; _anchor = true; }
                    else if ((x - _ax) * (x - _ax) + (y - _ay) * (y - _ay) >= 900) { _ax = x; _ay = y; Mark(); }
                }
                else Mark();
            }
            return CallNextHookEx(IntPtr.Zero, c, w, l);
        }

        private static void Mark()
        {
            Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out uint pid);
            if (pid != MyPid) Interlocked.Exchange(ref _last, (long)Native.GetTickCount64());
        }
    }

    internal enum LogKind { Joined, Kicked, Left }

    /// <summary>Læser Roblox' egen log for at se hvilket spil du er i, og om du bliver smidt ud.</summary>
    internal class RobloxLog
    {
        private static readonly Regex JoinRx = new Regex(@"! Joining game '[0-9a-fA-F\-]+' place (\d+)");
        private static readonly Regex KickRx = new Regex(@"disconnect reason to (\d+)");
        private string _file;
        private long _pos;

        public long LastPlaceId { get; private set; }

        public List<(LogKind kind, int code)> Poll()
        {
            var events = new List<(LogKind, int)>();
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "logs");
                if (!Directory.Exists(dir)) return events;
                var newest = new DirectoryInfo(dir).GetFiles("*Player*.log").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
                if (newest == null) return events;
                if (newest.FullName != _file)
                {
                    bool first = _file == null;
                    _file = newest.FullName;
                    _pos = 0;
                    var found = Read();
                    if (!first) events.AddRange(found); // gammel historik giver ingen beskeder
                }
                else events.AddRange(Read());
            }
            catch { }
            return events;
        }

        private List<(LogKind, int)> Read()
        {
            var events = new List<(LogKind, int)>();
            using (var fs = new FileStream(_file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (fs.Length < _pos) _pos = 0;
                if (fs.Length == _pos) return events;
                fs.Seek(_pos, SeekOrigin.Begin);
                var buf = new byte[fs.Length - _pos];
                int read = 0, n;
                while (read < buf.Length && (n = fs.Read(buf, read, buf.Length - read)) > 0) read += n;
                int end = Array.LastIndexOf(buf, (byte)'\n', read - 1);
                if (end < 0) return events;
                _pos += end + 1;
                foreach (var line in Encoding.UTF8.GetString(buf, 0, end + 1).Split('\n'))
                {
                    var j = JoinRx.Match(line);
                    if (j.Success) { long.TryParse(j.Groups[1].Value, out long p); LastPlaceId = p; events.Add((LogKind.Joined, 0)); continue; }
                    var k = KickRx.Match(line);
                    if (k.Success) { int.TryParse(k.Groups[1].Value, out int c); events.Add((LogKind.Kicked, c)); continue; }
                    if (line.Contains("leaveUGCGameInternal")) events.Add((LogKind.Left, 0));
                }
            }
            return events;
        }
    }
}
