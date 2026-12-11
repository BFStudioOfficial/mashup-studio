using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace Loopara
{
    internal enum PlayState { Idle, Running, WaitWindow, WaitUser, Done, WindowGone }

    /// <summary>Afspiller en makro på sin egen tråd, så programmet aldrig hakker.</summary>
    internal sealed class Player
    {
        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        private static long Now => Clock.ElapsedMilliseconds;

        private readonly Random _rng = new Random();
        private Thread _thread;
        private volatile bool _stop;
        private volatile int _done, _loop;
        private volatile PlayState _state;

        // Det, der er trykket ned lige nu - så vi altid kan slippe det igen
        private readonly HashSet<int> _keys = new HashSet<int>();
        private readonly HashSet<MouseBtn> _buttons = new HashSet<MouseBtn>();

        public int Actions => _done;
        public int Loop => _loop;
        public PlayState State => _state;
        public bool Running => _thread != null && _thread.IsAlive;

        /// <summary>Kaldes (på afspiller-tråden), når den stopper af sig selv.</summary>
        public event Action<PlayState> Finished;

        private IntPtr _target;
        private bool _human, _smart;
        private double _speed = 1;
        private long _startTick;

        public void Start(List<Step> steps, int repeat, double speed, bool human, bool smartPause, IntPtr target)
        {
            Stop();
            var copy = steps.Select(s => s.Clone()).ToList();
            _stop = false;
            _done = 0;
            _loop = 1;
            _human = human;
            _smart = smartPause;
            _speed = Math.Max(0.1, speed);
            _target = target;
            _startTick = (long)Native.GetTickCount64();
            _state = PlayState.Running;
            _thread = new Thread(() =>
            {
                Native.timeBeginPeriod(1); // præcis timing
                try
                {
                    for (int loop = 1; repeat <= 0 || loop <= repeat; loop++)
                    {
                        _loop = loop;
                        foreach (var s in copy)
                        {
                            if (!Gate() || !Do(s)) return;
                            if (!Wait(Scale(s.Delay))) return;
                        }
                    }
                    _state = PlayState.Done;
                }
                catch { _state = PlayState.Done; }
                finally
                {
                    ReleaseHeld();
                    Native.timeEndPeriod(1);
                    if (!_stop) Finished?.Invoke(_state);
                }
            }) { IsBackground = true, Name = "Player" };
            _thread.Start();
        }

        public void Stop()
        {
            _stop = true;
            var t = _thread;
            if (t != null && t != Thread.CurrentThread) t.Join(1500);
            _state = PlayState.Idle;
        }

        /// <summary>Venter, mens der skal holdes pause. Returnerer false, hvis afspilningen skal stoppe.</summary>
        private bool Gate()
        {
            List<int> keys = null;
            List<MouseBtn> buttons = null;
            try
            {
                while (!_stop)
                {
                    PlayState wait = PlayState.Running;
                    if (_target != IntPtr.Zero && !Native.IsWindow(_target)) { _state = PlayState.WindowGone; return false; }
                    if (_target != IntPtr.Zero && Native.Foreground() != _target) wait = PlayState.WaitWindow;
                    else if (_smart)
                    {
                        long last = InputWatcher.LastRealTick, now = (long)Native.GetTickCount64();
                        if (last > _startTick + 400 && now - last < 2500) wait = PlayState.WaitUser;
                    }
                    if (wait == PlayState.Running)
                    {
                        _state = PlayState.Running;
                        return true;
                    }
                    // Holder pause: slip alt, der er holdt nede, så det ikke "hænger" imens
                    if (keys == null)
                    {
                        keys = _keys.ToList();
                        buttons = _buttons.ToList();
                        ReleaseHeld();
                    }
                    _state = wait;
                    Thread.Sleep(100);
                }
                return false;
            }
            finally
            {
                // ... og tryk det ned igen, når pausen er slut
                if (keys != null && !_stop)
                {
                    foreach (int vk in keys) { Native.Key(vk, false); _keys.Add(vk); }
                    foreach (var b in buttons) { Native.Button(b, true); _buttons.Add(b); }
                }
            }
        }

        private bool Do(Step s)
        {
            switch (s.Kind)
            {
                case StepKind.Press:
                    Native.Key(s.Vk, false);
                    _keys.Add(s.Vk);
                    bool ok = Wait(Scale(Math.Max(15, s.Hold)));
                    Native.Key(s.Vk, true);
                    _keys.Remove(s.Vk);
                    _done++;
                    return ok;

                case StepKind.KeyDown:
                    Native.Key(s.Vk, false);
                    _keys.Add(s.Vk);
                    _done++;
                    return true;

                case StepKind.KeyUp:
                    Native.Key(s.Vk, true);
                    _keys.Remove(s.Vk);
                    _done++;
                    return true;

                case StepKind.Click:
                    MoveTo(s.X, s.Y, true);
                    Native.Button(s.Btn, true);
                    _buttons.Add(s.Btn);
                    bool ok2 = Wait(Scale(Math.Max(15, s.Hold)));
                    Native.Button(s.Btn, false);
                    _buttons.Remove(s.Btn);
                    _done++;
                    return ok2;

                case StepKind.Down:
                    MoveTo(s.X, s.Y, true);
                    Native.Button(s.Btn, true);
                    _buttons.Add(s.Btn);
                    _done++;
                    return true;

                case StepKind.Up:
                    MoveTo(s.X, s.Y, false);
                    Native.Button(s.Btn, false);
                    _buttons.Remove(s.Btn);
                    _done++;
                    return true;

                case StepKind.Move:
                    if (s.Path == null) MoveTo(s.X, s.Y, false);
                    else
                    {
                        // Fast tidsplan fra banens start, så små forsinkelser ikke hober sig op
                        long t0 = Now, at = 0;
                        foreach (var p in s.Path)
                        {
                            at += p.Dt;
                            if (!Wait((int)(t0 + at / _speed - Now))) return false;
                            MoveTo(p.X, p.Y, false);
                        }
                    }
                    _done++;
                    return true;

                case StepKind.Scroll:
                    MoveTo(s.X, s.Y, false);
                    Native.Wheel(s.Delta);
                    _done++;
                    return true;

                default: // Wait
                    return true;
            }
        }

        private void MoveTo(int x, int y, bool jitter)
        {
            if (jitter && _human) { x += _rng.Next(-2, 3); y += _rng.Next(-2, 3); }
            InputWatcher.Anchor(x, y); // før flytningen, så vores egen bevægelse ikke ligner brugerens
            Native.MoveTo(x, y);
        }

        private int Scale(int ms)
        {
            double v = ms / _speed;
            if (_human && ms > 30) v *= 0.9 + _rng.NextDouble() * 0.2;
            return (int)Math.Round(v);
        }

        private void ReleaseHeld()
        {
            foreach (int vk in _keys) Native.Key(vk, true);
            _keys.Clear();
            Native.ReleaseButtons(); // slip aldrig en knap nede
            _buttons.Clear();
        }

        private bool Wait(int ms)
        {
            if (ms <= 0) return !_stop;
            long until = Now + ms;
            while (!_stop)
            {
                long left = until - Now;
                if (left <= 0) return true;
                Thread.Sleep((int)Math.Min(15, Math.Max(1, left)));
            }
            return false;
        }
    }
}
