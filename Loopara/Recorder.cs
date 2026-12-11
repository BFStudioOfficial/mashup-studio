using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace Loopara
{
    /// <summary>
    /// Optager tastatur og mus, mens du spiller. Ignorerer F6/F7, klik i Looparas eget vindue
    /// og input, som programmer sender (kun det, DU gør, kommer med).
    /// </summary>
    internal static class Recorder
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

        private const int MaxEvents = 100000;
        private const int MoveEveryMs = 15; // ca. 60 musepositioner i sekundet er rigeligt

        private static readonly object Lock = new object();
        private static List<RawEvent> _events = new List<RawEvent>();
        private static Thread _thread;
        private static uint _tid;
        private static HookProc _kb, _ms;
        private static long _lastMoveT = -1000000;

        /// <summary>Kun til test: tag også imod input, som programmer sender.</summary>
        public static bool AcceptInjected;

        public static bool Recording => _thread != null;

        public static int Count { get { lock (Lock) return _events.Count; } }

        public static void Start()
        {
            if (_thread != null) return;
            lock (Lock) _events = new List<RawEvent>();
            _lastMoveT = -1000000;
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
            }) { IsBackground = true, Name = "Recorder" };
            _thread.Start();
            ready.WaitOne(2000);
        }

        /// <summary>Stopper og returnerer det optagede.</summary>
        public static List<RawEvent> Stop()
        {
            if (_thread != null)
            {
                PostThreadMessage(_tid, 0x12, IntPtr.Zero, IntPtr.Zero);
                _thread.Join(1000);
                _thread = null;
            }
            lock (Lock) return new List<RawEvent>(_events);
        }

        public static long Now => unchecked((uint)Environment.TickCount);

        private static void Add(RawEvent e)
        {
            lock (Lock) if (_events.Count < MaxEvents) _events.Add(e);
        }

        private static IntPtr Keyboard(int c, IntPtr w, IntPtr l)
        {
            if (c >= 0)
            {
                int vk = Marshal.ReadInt32(l, 0), flags = Marshal.ReadInt32(l, 8);
                long t = unchecked((uint)Marshal.ReadInt32(l, 12));
                int msg = (int)w;
                bool injected = (flags & 0x10) != 0;
                if ((!injected || AcceptInjected) && vk != 0x75 && vk != 0x76 && !Native.IsMine(Native.Foreground()))
                {
                    if (msg == 0x100 || msg == 0x104) Add(new RawEvent { Kind = RawKind.KeyDown, Vk = vk, T = t });
                    else if (msg == 0x101 || msg == 0x105) Add(new RawEvent { Kind = RawKind.KeyUp, Vk = vk, T = t });
                }
            }
            return CallNextHookEx(IntPtr.Zero, c, w, l);
        }

        private static IntPtr Mouse(int c, IntPtr w, IntPtr l)
        {
            if (c >= 0)
            {
                int x = Marshal.ReadInt32(l, 0), y = Marshal.ReadInt32(l, 4);
                int data = Marshal.ReadInt32(l, 8), flags = Marshal.ReadInt32(l, 12);
                long t = unchecked((uint)Marshal.ReadInt32(l, 16));
                bool injected = (flags & 0x1) != 0;
                if (!injected || AcceptInjected) Handle((int)w, x, y, data, t);
            }
            return CallNextHookEx(IntPtr.Zero, c, w, l);
        }

        private static void Handle(int msg, int x, int y, int data, long t)
        {
            if (msg == 0x200)
            {
                if (t - _lastMoveT < MoveEveryMs) return;
                if (Native.IsOverMine(x, y)) return;
                _lastMoveT = t;
                Add(new RawEvent { Kind = RawKind.Move, X = x, Y = y, T = t });
                return;
            }

            RawKind kind;
            MouseBtn btn = MouseBtn.Left;
            int delta = 0;
            switch (msg)
            {
                case 0x201: kind = RawKind.ButtonDown; break;
                case 0x202: kind = RawKind.ButtonUp; break;
                case 0x204: kind = RawKind.ButtonDown; btn = MouseBtn.Right; break;
                case 0x205: kind = RawKind.ButtonUp; btn = MouseBtn.Right; break;
                case 0x207: kind = RawKind.ButtonDown; btn = MouseBtn.Middle; break;
                case 0x208: kind = RawKind.ButtonUp; btn = MouseBtn.Middle; break;
                case 0x20B: kind = RawKind.ButtonDown; btn = (data >> 16) == 2 ? MouseBtn.X2 : MouseBtn.X1; break;
                case 0x20C: kind = RawKind.ButtonUp; btn = (data >> 16) == 2 ? MouseBtn.X2 : MouseBtn.X1; break;
                case 0x20A: kind = RawKind.Wheel; delta = (short)(data >> 16); break;
                default: return;
            }
            if (Native.IsOverMine(x, y)) return; // klik på Looparas egne knapper kommer ikke med
            // Et klik har altid sin egen position, så musen rammer det rigtige sted, også uden bevægelser
            Add(new RawEvent { Kind = kind, Btn = btn, X = x, Y = y, Delta = delta, T = t });
        }
    }
}
