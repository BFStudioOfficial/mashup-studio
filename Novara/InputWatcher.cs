using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace NovaAFK
{
    /// <summary>
    /// Smart pause: opdager når DU bruger mus/tastatur. Nova's egne (simulerede) tryk er markeret
    /// som "injected" af Windows og tæller derfor ikke med. Kører på sin egen tråd, så UI'et aldrig
    /// kan få dit input til at hakke.
    /// </summary>
    internal static class InputWatcher
    {
        private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr hMod, uint threadId);
        [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] private static extern int GetMessage(out MSG m, IntPtr h, uint min, uint max);
        [DllImport("user32.dll")] private static extern bool PeekMessage(out MSG m, IntPtr h, uint min, uint max, uint remove);
        [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint tid, uint msg, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

        [StructLayout(LayoutKind.Sequential)] private struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }
        [StructLayout(LayoutKind.Sequential)] private struct KBDLLHOOKSTRUCT { public uint vk, scan, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] private struct MSLLHOOKSTRUCT { public int x, y; public uint data, flags, time; public IntPtr extra; }

        private const int WH_KEYBOARD_LL = 13, WH_MOUSE_LL = 14;
        private const uint LLKHF_INJECTED = 0x10, LLMHF_INJECTED = 0x01, WM_MOUSEMOVE = 0x200, WM_QUIT = 0x12;

        private static readonly uint MyPid = (uint)Environment.ProcessId;
        private static long _lastReal;
        private static Thread _thread;
        private static uint _threadId;
        private static HookProc _kbProc, _msProc; // holdes i live, så GC ikke fjerner dem
        private static int _ax, _ay;
        private static bool _hasAnchor;

        /// <summary>Environment.TickCount64 for sidste rigtige input fra brugeren.</summary>
        public static long LastRealTick => Interlocked.Read(ref _lastReal);

        public static bool Running => _thread != null;

        public static void Start()
        {
            if (_thread != null) return;
            var ready = new ManualResetEventSlim();
            _thread = new Thread(() =>
            {
                _threadId = GetCurrentThreadId();
                PeekMessage(out _, IntPtr.Zero, 0, 0, 0); // opret beskedkøen
                _kbProc = KeyboardProc;
                _msProc = MouseProc;
                IntPtr mod = GetModuleHandle(null);
                IntPtr kb = SetWindowsHookEx(WH_KEYBOARD_LL, _kbProc, mod, 0);
                IntPtr ms = SetWindowsHookEx(WH_MOUSE_LL, _msProc, mod, 0);
                ready.Set();
                while (GetMessage(out _, IntPtr.Zero, 0, 0) > 0) { }
                if (kb != IntPtr.Zero) UnhookWindowsHookEx(kb);
                if (ms != IntPtr.Zero) UnhookWindowsHookEx(ms);
            }) { IsBackground = true, Name = "Nova input watcher" };
            _thread.Start();
            ready.Wait(2000);
        }

        public static void Stop()
        {
            if (_thread == null) return;
            PostThreadMessage(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
            _thread = null;
            _hasAnchor = false;
        }

        private static IntPtr KeyboardProc(int code, IntPtr w, IntPtr l)
        {
            if (code >= 0)
            {
                var k = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(l);
                if ((k.flags & LLKHF_INJECTED) == 0) Mark();
            }
            return CallNextHookEx(IntPtr.Zero, code, w, l);
        }

        private static IntPtr MouseProc(int code, IntPtr w, IntPtr l)
        {
            if (code >= 0)
            {
                var m = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(l);
                if ((m.flags & LLMHF_INJECTED) == 0)
                {
                    if ((uint)w == WM_MOUSEMOVE)
                    {
                        // Små rystelser (bordet, musen der glider) tæller ikke - kun rigtige bevægelser
                        if (!_hasAnchor) { _ax = m.x; _ay = m.y; _hasAnchor = true; }
                        else
                        {
                            int dx = m.x - _ax, dy = m.y - _ay;
                            if (dx * dx + dy * dy >= 30 * 30) { _ax = m.x; _ay = m.y; Mark(); }
                        }
                    }
                    else Mark(); // klik og scroll
                }
            }
            return CallNextHookEx(IntPtr.Zero, code, w, l);
        }

        private static void Mark()
        {
            // Når du klikker rundt i Nova selv, er det ikke "at spille"
            GetWindowThreadProcessId(GetForegroundWindow(), out uint pid);
            if (pid == MyPid) return;
            Interlocked.Exchange(ref _lastReal, Environment.TickCount64);
        }
    }
}
