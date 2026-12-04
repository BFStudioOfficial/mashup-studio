using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace NovaLite
{
    /// <summary>Tastetryk, klik og vinduesfokus.</summary>
    internal static class Native
    {
        public const ushort SC_W = 0x11, SC_A = 0x1E, SC_S = 0x1F, SC_D = 0x20, SC_SPACE = 0x39, SC_LEFT = 0x4B, SC_RIGHT = 0x4D;

        [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Explicit)] private struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint type; public InputUnion u; }
        [StructLayout(LayoutKind.Sequential)] private struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }

        [DllImport("user32.dll")] private static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr h);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll")] public static extern ulong GetTickCount64();
        [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint a, uint b, bool attach);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);

        private static void Send(INPUT i) => SendInput(1, new[] { i }, Marshal.SizeOf(typeof(INPUT)));

        private static void Key(ushort scan, bool up, bool ext)
        {
            var i = new INPUT { type = 1 };
            i.u.ki.wScan = scan;
            i.u.ki.dwFlags = 0x8 | (up ? 0x2u : 0) | (ext ? 0x1u : 0);
            Send(i);
        }

        public static void Hold(ushort scan, int ms, bool ext = false)
        {
            Key(scan, false, ext);
            Thread.Sleep(ms);
            Key(scan, true, ext);
        }

        public static void Click()
        {
            var i = new INPUT { type = 0 };
            i.u.mi.dwFlags = 0x2; Send(i);
            Thread.Sleep(60);
            i.u.mi.dwFlags = 0x4; Send(i);
        }

        public static void ReleaseAll()
        {
            foreach (var sc in new[] { SC_W, SC_A, SC_S, SC_D, SC_SPACE }) Key(sc, true, false);
            Key(SC_LEFT, true, true);
            Key(SC_RIGHT, true, true);
        }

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

        public static bool CursorInside(IntPtr w) =>
            GetCursorPos(out var p) && GetWindowRect(w, out var r) && p.X >= r.L && p.X < r.R && p.Y >= r.T && p.Y < r.B;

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

        /// <summary>Én lille "jeg er her stadig"-runde. Sender kun taster, mens Roblox er i front.</summary>
        public static bool Perform(bool walk, bool jump, bool camera, bool click, Func<bool> cancelled)
        {
            IntPtr roblox = FindRoblox();
            if (roblox == IntPtr.Zero || !(walk || jump || camera || click)) return false;
            if (GetForegroundWindow() != roblox)
            {
                bool min = IsIconic(roblox);
                if (!ForceForeground(roblox)) return false;
                Thread.Sleep(min ? 700 : 250);
            }

            var rng = new Random();
            bool Ok() => !cancelled() && GetForegroundWindow() == roblox;
            bool did = false;
            if (walk && Ok())
            {
                bool fwd = rng.Next(2) == 0;
                int ms = rng.Next(180, 380);
                Hold(fwd ? SC_W : SC_A, ms);
                Thread.Sleep(rng.Next(90, 180));
                if (Ok()) Hold(fwd ? SC_S : SC_D, ms);
                Thread.Sleep(150);
                did = true;
            }
            if (jump && Ok())
            {
                Hold(SC_SPACE, 90);
                Thread.Sleep(500);
                did = true;
            }
            if (camera && Ok())
            {
                int ms = rng.Next(120, 240);
                Hold(SC_LEFT, ms, true);
                Thread.Sleep(100);
                if (Ok()) Hold(SC_RIGHT, ms, true);
                did = true;
            }
            if (click && Ok() && CursorInside(roblox)) { Click(); did = true; }
            return did;
        }
    }
}
