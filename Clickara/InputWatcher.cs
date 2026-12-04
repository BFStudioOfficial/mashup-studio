using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Clickara
{
    /// <summary>
    /// Opdager når DU bruger musen eller tastaturet, så klikkeren kan holde pause.
    /// Clickaras egne klik er "injected" og tæller ikke, og det gør F6/F7 heller ikke.
    /// </summary>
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

        private const int MoveThreshold = 40; // px - små rystelser tæller ikke
        private static long _last;
        private static Thread _thread;
        private static uint _tid;
        private static HookProc _kb, _ms;
        private static int _ax, _ay;
        private static volatile bool _anchor;

        public static long LastRealTick => Interlocked.Read(ref _last);

        public static void Start()
        {
            if (_thread != null) return;
            Interlocked.Exchange(ref _last, 0);
            _anchor = false;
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
        }

        /// <summary>Klikkeren har selv flyttet musen hertil - mål brugerens bevægelser herfra.</summary>
        public static void Anchor(int x, int y)
        {
            _ax = x; _ay = y; _anchor = true;
        }

        private static IntPtr Keyboard(int c, IntPtr w, IntPtr l)
        {
            if (c >= 0 && (Marshal.ReadInt32(l, 8) & 0x10) == 0)
            {
                int vk = Marshal.ReadInt32(l, 0);
                if (vk != 0x75 && vk != 0x76) Mark(); // F6 / F7
            }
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
                    else if ((x - _ax) * (x - _ax) + (y - _ay) * (y - _ay) >= MoveThreshold * MoveThreshold) { _ax = x; _ay = y; Mark(); }
                }
                else Mark();
            }
            return CallNextHookEx(IntPtr.Zero, c, w, l);
        }

        private static void Mark() => Interlocked.Exchange(ref _last, (long)Native.GetTickCount64());
    }
}
