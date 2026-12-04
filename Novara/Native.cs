using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace NovaAFK
{
    /// <summary>Windows-kald: simulerede tastetryk/klik, vinduesfokus og hotkeys.</summary>
    internal static class Native
    {
        // Scancodes (virker i spil, også Roblox)
        public const ushort SC_W = 0x11, SC_A = 0x1E, SC_S = 0x1F, SC_D = 0x20, SC_SPACE = 0x39;
        public const ushort SC_LEFT = 0x4B, SC_RIGHT = 0x4D; // "extended" taster

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT { public uint type; public InputUnion u; }
        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X, Y; }

        [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint a, uint b, bool attach);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);

        private const uint INPUT_MOUSE = 0, INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_EXTENDEDKEY = 0x0001, KEYEVENTF_KEYUP = 0x0002, KEYEVENTF_SCANCODE = 0x0008;
        private const uint MOUSEEVENTF_LEFTDOWN = 0x0002, MOUSEEVENTF_LEFTUP = 0x0004;
        public const int SW_MINIMIZE = 6, SW_RESTORE = 9;

        private static void Send(INPUT input) =>
            SendInput(1, new[] { input }, Marshal.SizeOf(typeof(INPUT)));

        private static void Key(ushort scan, bool up, bool extended)
        {
            var i = new INPUT { type = INPUT_KEYBOARD };
            i.u.ki.wScan = scan;
            i.u.ki.dwFlags = KEYEVENTF_SCANCODE | (up ? KEYEVENTF_KEYUP : 0) | (extended ? KEYEVENTF_EXTENDEDKEY : 0);
            Send(i);
        }

        public static void Hold(ushort scan, int ms, bool extended = false)
        {
            Key(scan, false, extended);
            Thread.Sleep(ms);
            Key(scan, true, extended);
        }

        public static void Click()
        {
            var down = new INPUT { type = INPUT_MOUSE };
            down.u.mi.dwFlags = MOUSEEVENTF_LEFTDOWN;
            Send(down);
            Thread.Sleep(60);
            var up = new INPUT { type = INPUT_MOUSE };
            up.u.mi.dwFlags = MOUSEEVENTF_LEFTUP;
            Send(up);
        }

        /// <summary>Slip alle taster vi bruger, så intet kan sidde fast.</summary>
        public static void ReleaseAll()
        {
            foreach (var sc in new[] { SC_W, SC_A, SC_S, SC_D, SC_SPACE }) Key(sc, true, false);
            Key(SC_LEFT, true, true);
            Key(SC_RIGHT, true, true);
        }

        /// <summary>Millisekunder siden brugeren sidst rørte mus/tastatur.</summary>
        public static uint IdleMilliseconds()
        {
            var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO)) };
            if (!GetLastInputInfo(ref info)) return uint.MaxValue;
            return unchecked((uint)Environment.TickCount - info.dwTime);
        }

        /// <summary>Tidspunkt (TickCount) for seneste input - bruges til at se om det var os eller brugeren.</summary>
        public static uint LastInputTick()
        {
            var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO)) };
            return GetLastInputInfo(ref info) ? info.dwTime : 0;
        }

        /// <summary>Find Roblox-klientens vindue (ikke Roblox Studio).</summary>
        public static IntPtr FindRoblox()
        {
            try
            {
                foreach (var p in Process.GetProcessesByName("RobloxPlayerBeta"))
                {
                    using (p)
                    {
                        var h = p.MainWindowHandle;
                        if (h != IntPtr.Zero) return h;
                    }
                }
            }
            catch { }
            return FindWindow(null, "Roblox"); // fx Microsoft Store-udgaven
        }

        public static int WindowPid(IntPtr window)
        {
            GetWindowThreadProcessId(window, out uint pid);
            return (int)pid;
        }

        public static bool GetRect(IntPtr window, out int left, out int top, out int right, out int bottom)
        {
            bool ok = GetWindowRect(window, out var r);
            left = r.Left; top = r.Top; right = r.Right; bottom = r.Bottom;
            return ok;
        }

        public static bool CursorInside(IntPtr window)
        {
            if (!GetCursorPos(out var p) || !GetWindowRect(window, out var r)) return false;
            return p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom;
        }

        /// <summary>Hent et vindue frem, også når vi ikke selv er i fokus.</summary>
        public static bool ForceForeground(IntPtr h)
        {
            if (IsIconic(h)) ShowWindow(h, SW_RESTORE);
            var fg = GetForegroundWindow();
            if (fg == h) return true;

            uint fgThread = GetWindowThreadProcessId(fg, out _);
            uint me = GetCurrentThreadId();
            bool attached = fgThread != 0 && fgThread != me && AttachThreadInput(me, fgThread, true);
            BringWindowToTop(h);
            SetForegroundWindow(h);
            if (attached) AttachThreadInput(me, fgThread, false);

            for (int i = 0; i < 10 && GetForegroundWindow() != h; i++) Thread.Sleep(20);
            if (GetForegroundWindow() != h)
            {
                // Windows tillader fokusskift efter et tastetryk (ALT-tricket)
                keybd_event(0x12, 0, 0, UIntPtr.Zero);
                SetForegroundWindow(h);
                keybd_event(0x12, 0, 0x0002, UIntPtr.Zero);
                for (int i = 0; i < 10 && GetForegroundWindow() != h; i++) Thread.Sleep(20);
            }
            return GetForegroundWindow() == h;
        }
    }
}
