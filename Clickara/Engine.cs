using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace Clickara
{
    internal enum StepKind { Left, Right, Double, Key }

    /// <summary>Ét trin i en sekvens: klik et sted på skærmen, eller tryk en tast. Derefter vent Delay ms.</summary>
    internal sealed class Step
    {
        public StepKind Kind = StepKind.Left;
        public int X, Y;
        public int Delay = 500;
        public int Vk = 0x45; // E

        public Step Clone() => (Step)MemberwiseClone();

        public override string ToString() =>
            string.Join(";", Kind, X.ToString(CultureInfo.InvariantCulture), Y.ToString(CultureInfo.InvariantCulture),
                        Delay.ToString(CultureInfo.InvariantCulture), Vk.ToString(CultureInfo.InvariantCulture));

        public static Step Parse(string line)
        {
            var p = line.Split(';');
            if (p.Length < 5 || !Enum.TryParse(p[0], out StepKind kind)) return null;
            int I(string s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
            return new Step { Kind = kind, X = I(p[1]), Y = I(p[2]), Delay = Math.Max(0, I(p[3])), Vk = I(p[4]) };
        }
    }

    internal enum EngineState { Idle, Running, WaitWindow, WaitUser, Done, WindowGone }

    /// <summary>Selve klikkeren. Kører på sin egen tråd, så programmet aldrig hakker.</summary>
    internal sealed class Clicker
    {
        private readonly Random _rng = new Random();
        private Thread _thread;
        private volatile bool _stop;
        private volatile int _clicks, _loop;
        private volatile EngineState _state;

        public int Clicks => _clicks;
        public int Loop => _loop;
        public EngineState State => _state;
        public bool Running => _thread != null && _thread.IsAlive;

        /// <summary>Kaldes (på klikker-tråden), når den stopper af sig selv.</summary>
        public event Action<EngineState> Finished;

        // Indstillinger for den aktuelle kørsel
        private IntPtr _target;
        private bool _human, _smart;
        private long _startTick;

        public void StartSpots(List<Step> steps, int repeat, bool human, bool smartPause, IntPtr target)
        {
            var copy = steps.Select(s => s.Clone()).ToList();
            Begin(human, smartPause, target, () =>
            {
                for (int loop = 1; repeat <= 0 || loop <= repeat; loop++)
                {
                    _loop = loop;
                    foreach (var s in copy)
                    {
                        if (!Gate()) return;
                        Do(s);
                        if (!Wait(Jitter(s.Delay))) return;
                    }
                }
                _state = EngineState.Done;
            });
        }

        public void StartSimple(int intervalMs, StepKind kind, int limit, bool human, IntPtr target)
        {
            intervalMs = Math.Max(10, intervalMs); // højst 100 klik i sekundet
            Begin(human, false, target, () =>
            {
                // Fast rytme: næste klik planlægges ud fra uret, så små forsinkelser ikke hober sig op
                long next = (long)Native.GetTickCount64();
                while (limit <= 0 || _clicks < limit)
                {
                    if (!Gate()) return;
                    long now = (long)Native.GetTickCount64();
                    if (now - next > intervalMs) next = now; // efter en pause: start rytmen forfra
                    int hold = Math.Min(30, Math.Max(5, intervalMs / 3));
                    ClickHere(kind, hold);
                    next += Jitter(intervalMs);
                    if (!Wait((int)(next - (long)Native.GetTickCount64()))) return;
                }
                _state = EngineState.Done;
            });
        }

        public void Stop()
        {
            _stop = true;
            var t = _thread;
            if (t != null && t != Thread.CurrentThread) t.Join(1500);
            _state = EngineState.Idle;
        }

        private void Begin(bool human, bool smart, IntPtr target, Action body)
        {
            Stop();
            _stop = false;
            _clicks = 0;
            _loop = 1;
            _human = human;
            _smart = smart;
            _target = target;
            _startTick = (long)Native.GetTickCount64();
            _state = EngineState.Running;
            _thread = new Thread(() =>
            {
                Native.timeBeginPeriod(1); // præcis timing, også ved mange klik i sekundet
                try { body(); }
                catch { _state = EngineState.Done; }
                finally
                {
                    Native.timeEndPeriod(1);
                    Native.Button(false, false); // slip aldrig en knap nede
                    Native.Button(true, false);
                }
                if (!_stop) Finished?.Invoke(_state);
            }) { IsBackground = true, Name = "Clicker" };
            _thread.Start();
        }

        /// <summary>Venter, mens der skal holdes pause. Returnerer false, hvis klikkeren skal stoppe.</summary>
        private bool Gate()
        {
            while (!_stop)
            {
                if (_target != IntPtr.Zero && !Native.IsWindow(_target)) { _state = EngineState.WindowGone; return false; }
                if (_target != IntPtr.Zero && Native.Foreground() != _target) { _state = EngineState.WaitWindow; Thread.Sleep(100); continue; }
                if (_smart)
                {
                    long last = InputWatcher.LastRealTick, now = (long)Native.GetTickCount64();
                    if (last > _startTick + 400 && now - last < 2500) { _state = EngineState.WaitUser; Thread.Sleep(100); continue; }
                }
                _state = EngineState.Running;
                return true;
            }
            return false;
        }

        private void Do(Step s)
        {
            if (s.Kind == StepKind.Key)
            {
                Native.Press(s.Vk, _human ? _rng.Next(40, 90) : 50);
                _clicks++;
                return;
            }
            int x = s.X, y = s.Y;
            if (_human) { x += _rng.Next(-3, 4); y += _rng.Next(-3, 4); }
            InputWatcher.Anchor(x, y); // før flytningen, så vores egen bevægelse ikke ligner brugerens
            Native.MoveTo(x, y);
            Thread.Sleep(_human ? _rng.Next(25, 55) : 25); // giv spillet tid til at se musen ankomme
            ClickHere(s.Kind, _human ? _rng.Next(30, 70) : 35);
        }

        private void ClickHere(StepKind kind, int hold)
        {
            bool right = kind == StepKind.Right;
            Native.Click(right, hold);
            if (kind == StepKind.Double)
            {
                Thread.Sleep(60);
                Native.Click(false, hold);
            }
            _clicks++;
        }

        private int Jitter(int ms) => _human && ms > 0 ? (int)(ms * (0.85 + _rng.NextDouble() * 0.3)) : ms;

        private bool Wait(int ms)
        {
            if (ms <= 0) return !_stop;
            var until = Native.GetTickCount64() + (ulong)ms;
            while (!_stop)
            {
                long left = (long)until - (long)Native.GetTickCount64();
                if (left <= 0) return true;
                Thread.Sleep((int)Math.Min(15, Math.Max(1, left)));
            }
            return false;
        }
    }
}
