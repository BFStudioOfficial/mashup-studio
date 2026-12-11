using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Loopara
{
    /// <summary>Mus, taster og vinduer via Windows API.</summary>
    internal static class Native
    {
        [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Explicit)] private struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint type; public InputUnion u; }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct LASTINPUTINFO { public uint cbSize, dwTime; }

        [DllImport("user32.dll")] private static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr h);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll")] public static extern ulong GetTickCount64();
        [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint a, uint b, bool attach);
        [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);
        [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint type);
        [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr h, StringBuilder s, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);

        [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] public static extern uint timeEndPeriod(uint ms);

        private static readonly uint MyPid = (uint)Process.GetCurrentProcess().Id;

        private static void Send(INPUT i) => SendInput(1, new[] { i }, Marshal.SizeOf(typeof(INPUT)));

        // ---------- Mus ----------

        public static POINT Cursor()
        {
            GetCursorPos(out var p);
            return p;
        }

        /// <summary>Flytter musen som en "rigtig" bevægelse (så spil opdager den), og sætter den præcist bagefter.</summary>
        public static void MoveTo(int x, int y)
        {
            int vx = GetSystemMetrics(76), vy = GetSystemMetrics(77), vw = GetSystemMetrics(78), vh = GetSystemMetrics(79);
            var i = new INPUT { type = 0 };
            i.u.mi.dx = (int)Math.Round((x - vx) * 65535.0 / Math.Max(1, vw - 1));
            i.u.mi.dy = (int)Math.Round((y - vy) * 65535.0 / Math.Max(1, vh - 1));
            i.u.mi.dwFlags = 0x0001 | 0x8000 | 0x4000; // MOVE | ABSOLUTE | VIRTUALDESK
            Send(i);
            SetCursorPos(x, y);
        }

        public static void Button(MouseBtn b, bool down)
        {
            var i = new INPUT { type = 0 };
            switch (b)
            {
                case MouseBtn.Right: i.u.mi.dwFlags = down ? 0x08u : 0x10u; break;
                case MouseBtn.Middle: i.u.mi.dwFlags = down ? 0x20u : 0x40u; break;
                case MouseBtn.X1: case MouseBtn.X2:
                    i.u.mi.dwFlags = down ? 0x80u : 0x100u;
                    i.u.mi.mouseData = b == MouseBtn.X1 ? 1u : 2u;
                    break;
                default: i.u.mi.dwFlags = down ? 0x02u : 0x04u; break;
            }
            Send(i);
        }

        /// <summary>Musehjul: 120 = ét hak op, -120 = ét hak ned.</summary>
        public static void Wheel(int delta)
        {
            var i = new INPUT { type = 0 };
            i.u.mi.dwFlags = 0x0800;
            i.u.mi.mouseData = unchecked((uint)delta);
            Send(i);
        }

        /// <summary>Slip alle museknapper (bruges, når noget går galt eller afspilningen stopper).</summary>
        public static void ReleaseButtons()
        {
            foreach (MouseBtn b in Enum.GetValues(typeof(MouseBtn))) Button(b, false);
        }

        /// <summary>Lille ryk frem og tilbage (anti-AFK).</summary>
        public static void Wiggle()
        {
            var i = new INPUT { type = 0 };
            i.u.mi.dwFlags = 0x0001;
            i.u.mi.dx = 6; Send(i);
            Thread.Sleep(80);
            i.u.mi.dx = -6; Send(i);
        }

        // ---------- Taster ----------

        private static bool Extended(int vk) =>
            (vk >= 0x21 && vk <= 0x28) || vk == 0x2D || vk == 0x2E || vk == 0x5B || vk == 0x5C || vk == 0x6F || vk == 0xA3 || vk == 0xA5 || vk == 0x90;

        public static void Key(int vk, bool up)
        {
            var i = new INPUT { type = 1 };
            uint scan = MapVirtualKey((uint)vk, 0);
            if (scan != 0)
            {
                // Scancodes virker i spil (Roblox m.fl. læser dem i stedet for virtuelle koder)
                i.u.ki.wScan = (ushort)scan;
                i.u.ki.dwFlags = 0x8 | (up ? 0x2u : 0) | (Extended(vk) ? 0x1u : 0);
            }
            else
            {
                i.u.ki.wVk = (ushort)vk;
                i.u.ki.dwFlags = up ? 0x2u : 0;
            }
            Send(i);
        }

        public static void Press(int vk, int holdMs)
        {
            Key(vk, false);
            Thread.Sleep(holdMs);
            Key(vk, true);
        }

        // ---------- Vinduer ----------

        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT p);

        /// <summary>Ligger dette punkt på skærmen over et af Looparas egne vinduer?</summary>
        public static bool IsOverMine(int x, int y) => IsMine(Root(WindowFromPoint(new POINT { X = x, Y = y })));

        public static IntPtr Root(IntPtr h) => h == IntPtr.Zero ? h : GetAncestor(h, 2);
        public static IntPtr Foreground() => Root(GetForegroundWindow());

        public static bool IsMine(IntPtr h)
        {
            GetWindowThreadProcessId(h, out uint pid);
            return pid == MyPid;
        }

        public static string Title(IntPtr h)
        {
            var sb = new StringBuilder(256);
            GetWindowText(h, sb, sb.Capacity);
            return sb.ToString();
        }

        /// <summary>Et "rigtigt" vindue at låse til: ikke skrivebordet, proceslinjen eller os selv.</summary>
        public static bool IsUsable(IntPtr h) =>
            h != IntPtr.Zero && IsWindow(h) && IsWindowVisible(h) && !IsMine(h) && Title(h).Length > 0;

        public static IntPtr FindRoblox()
        {
            try
            {
                foreach (var p in Process.GetProcessesByName("RobloxPlayerBeta"))
                    using (p) if (p.MainWindowHandle != IntPtr.Zero) return p.MainWindowHandle;
            }
            catch { }
            return FindWindow(null, "Roblox");
        }

        public static bool ForceForeground(IntPtr h)
        {
            if (IsIconic(h)) ShowWindow(h, 9);
            var fg = GetForegroundWindow();
            if (fg == h) return true;
            uint fgThread = GetWindowThreadProcessId(fg, out _), me = GetCurrentThreadId();
            bool attached = fgThread != 0 && fgThread != me && AttachThreadInput(me, fgThread, true);
            BringWindowToTop(h);
            SetForegroundWindow(h);
            if (attached) AttachThreadInput(me, fgThread, false);
            for (int i = 0; i < 10 && GetForegroundWindow() != h; i++) Thread.Sleep(20);
            if (GetForegroundWindow() != h)
            {
                keybd_event(0x12, 0, 0, UIntPtr.Zero); // ALT-tricket
                SetForegroundWindow(h);
                keybd_event(0x12, 0, 2, UIntPtr.Zero);
                for (int i = 0; i < 10 && GetForegroundWindow() != h; i++) Thread.Sleep(20);
            }
            return GetForegroundWindow() == h;
        }

        /// <summary>Millisekunder siden sidste input (mus eller tastatur) på hele PC'en.</summary>
        public static uint IdleMs()
        {
            var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO)) };
            return GetLastInputInfo(ref info) ? unchecked((uint)Environment.TickCount - info.dwTime) : 0;
        }
    }
}
