using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Loopara
{
    internal enum MouseBtn { Left, Right, Middle, X1, X2 }

    internal enum StepKind
    {
        Press,   // tryk en tast (ned + op)
        KeyDown, // hold en tast nede ...
        KeyUp,   // ... og slip den igen
        Click,   // flyt musen og klik
        Down,    // tryk en museknap ned (fx for at trække)
        Up,      // slip museknappen
        Move,    // flyt musen (én position eller en hel bane)
        Scroll,  // musehjul
        Wait     // bare vent
    }

    internal struct PathPoint
    {
        public int Dt, X, Y; // Dt = ms siden forrige punkt
    }

    /// <summary>Ét trin i en makro. Delay = ventetid efter trinnet.</summary>
    internal sealed class Step
    {
        public StepKind Kind = StepKind.Press;
        public int Vk = 0x45; // E
        public MouseBtn Btn = MouseBtn.Left;
        public int X, Y;
        public int Hold = 60;  // Press / Click: hvor længe tasten/knappen holdes nede
        public int Delta;      // Scroll: 120 pr. hak (negativ = ned)
        public int Delay = 300;
        public List<PathPoint> Path; // Move: banen (null = hop direkte til X,Y)

        public bool HasPoint => Kind == StepKind.Click || Kind == StepKind.Down || Kind == StepKind.Up || Kind == StepKind.Scroll || Kind == StepKind.Move;
        public bool IsMouseButton => Kind == StepKind.Click || Kind == StepKind.Down || Kind == StepKind.Up;
        public bool IsKey => Kind == StepKind.Press || Kind == StepKind.KeyDown || Kind == StepKind.KeyUp;

        /// <summary>Hvor lang tid selve trinnet tager (uden Delay).</summary>
        public int Duration =>
            Kind == StepKind.Press || Kind == StepKind.Click ? Hold
            : Kind == StepKind.Move && Path != null ? Path.Sum(p => p.Dt)
            : 0;

        public Step Clone()
        {
            var s = (Step)MemberwiseClone();
            if (Path != null) s.Path = new List<PathPoint>(Path);
            return s;
        }

        private static string N(int v) => v.ToString(CultureInfo.InvariantCulture);

        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.Append(Kind).Append(';').Append(N(Vk)).Append(';').Append(Btn).Append(';')
              .Append(N(X)).Append(';').Append(N(Y)).Append(';').Append(N(Hold)).Append(';')
              .Append(N(Delta)).Append(';').Append(N(Delay)).Append(';');
            if (Path != null) sb.Append(string.Join(" ", Path.Select(p => N(p.Dt) + "," + N(p.X) + "," + N(p.Y))));
            return sb.ToString();
        }

        public static Step Parse(string line)
        {
            var p = (line ?? "").Split(';');
            if (p.Length < 8 || !Enum.TryParse(p[0], out StepKind kind)) return null;
            int I(string s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
            Enum.TryParse(p[2], out MouseBtn btn);
            var step = new Step
            {
                Kind = kind, Vk = I(p[1]), Btn = btn, X = I(p[3]), Y = I(p[4]),
                Hold = Math.Max(0, I(p[5])), Delta = I(p[6]), Delay = Math.Max(0, I(p[7]))
            };
            if (p.Length > 8 && p[8].Length > 0)
            {
                step.Path = new List<PathPoint>();
                foreach (var pt in p[8].Split(' '))
                {
                    var c = pt.Split(',');
                    if (c.Length == 3) step.Path.Add(new PathPoint { Dt = Math.Max(0, I(c[0])), X = I(c[1]), Y = I(c[2]) });
                }
                if (step.Path.Count == 0) step.Path = null;
            }
            return step;
        }

        public static int TotalMs(IEnumerable<Step> steps) => steps.Sum(s => s.Duration + s.Delay);
    }

    internal enum RawKind { KeyDown, KeyUp, ButtonDown, ButtonUp, Move, Wheel }

    /// <summary>Én rå hændelse fra optageren, med tidspunkt i ms.</summary>
    internal struct RawEvent
    {
        public RawKind Kind;
        public long T;
        public int Vk, X, Y, Delta;
        public MouseBtn Btn;
    }

    /// <summary>Laver de rå hændelser om til trin, man kan læse og rette i.</summary>
    internal static class MacroBuilder
    {
        public static List<Step> Build(List<RawEvent> input, bool keepMoves, long stopT)
        {
            var raw = Clean(input, keepMoves);
            var steps = new List<Step>();
            var start = new List<long>();
            var end = new List<long>();

            void Add(Step s, long t0, long t1) { steps.Add(s); start.Add(t0); end.Add(t1); }

            for (int i = 0; i < raw.Count;)
            {
                var r = raw[i];
                switch (r.Kind)
                {
                    case RawKind.KeyDown:
                        if (i + 1 < raw.Count && raw[i + 1].Kind == RawKind.KeyUp && raw[i + 1].Vk == r.Vk)
                        {
                            Add(new Step { Kind = StepKind.Press, Vk = r.Vk, Hold = (int)(raw[i + 1].T - r.T) }, r.T, raw[i + 1].T);
                            i += 2;
                        }
                        else { Add(new Step { Kind = StepKind.KeyDown, Vk = r.Vk }, r.T, r.T); i++; }
                        break;

                    case RawKind.KeyUp:
                        Add(new Step { Kind = StepKind.KeyUp, Vk = r.Vk }, r.T, r.T);
                        i++;
                        break;

                    case RawKind.ButtonDown:
                    {
                        // Små rystelser mellem ned og op tæller ikke - så er det stadig bare et klik
                        int j = i + 1;
                        while (j < raw.Count && raw[j].Kind == RawKind.Move && Math.Abs(raw[j].X - r.X) <= 3 && Math.Abs(raw[j].Y - r.Y) <= 3) j++;
                        if (j < raw.Count && raw[j].Kind == RawKind.ButtonUp && raw[j].Btn == r.Btn)
                        {
                            Add(new Step { Kind = StepKind.Click, Btn = r.Btn, X = r.X, Y = r.Y, Hold = (int)(raw[j].T - r.T) }, r.T, raw[j].T);
                            i = j + 1;
                        }
                        else { Add(new Step { Kind = StepKind.Down, Btn = r.Btn, X = r.X, Y = r.Y }, r.T, r.T); i++; }
                        break;
                    }

                    case RawKind.ButtonUp:
                        Add(new Step { Kind = StepKind.Up, Btn = r.Btn, X = r.X, Y = r.Y }, r.T, r.T);
                        i++;
                        break;

                    case RawKind.Wheel:
                        Add(new Step { Kind = StepKind.Scroll, Delta = r.Delta, X = r.X, Y = r.Y }, r.T, r.T);
                        i++;
                        break;

                    default: // Move: saml alle bevægelser i træk til én bane
                    {
                        int j = i;
                        var path = new List<PathPoint>();
                        long prev = r.T;
                        while (j < raw.Count && raw[j].Kind == RawKind.Move)
                        {
                            path.Add(new PathPoint { Dt = (int)(raw[j].T - prev), X = raw[j].X, Y = raw[j].Y });
                            prev = raw[j].T;
                            j++;
                        }
                        var last = path[path.Count - 1];
                        Add(new Step { Kind = StepKind.Move, X = last.X, Y = last.Y, Path = path.Count > 1 ? path : null }, r.T, prev);
                        i = j;
                        break;
                    }
                }
            }

            for (int k = 0; k < steps.Count; k++)
            {
                long next = k + 1 < steps.Count ? start[k + 1] : stopT;
                int gap = (int)Math.Max(0, next - end[k]);
                steps[k].Delay = k + 1 < steps.Count ? gap : Math.Min(gap, 1000);
            }
            return steps;
        }

        /// <summary>Fjerner gentagne tast-ned (når man holder en tast), og "slip" uden et "tryk" fra før optagelsen.</summary>
        private static List<RawEvent> Clean(List<RawEvent> input, bool keepMoves)
        {
            var keys = new HashSet<int>();
            var buttons = new HashSet<MouseBtn>();
            var o = new List<RawEvent>(input.Count);
            foreach (var r in input)
            {
                switch (r.Kind)
                {
                    case RawKind.KeyDown: if (keys.Add(r.Vk)) o.Add(r); break;
                    case RawKind.KeyUp: if (keys.Remove(r.Vk)) o.Add(r); break;
                    case RawKind.ButtonDown: if (buttons.Add(r.Btn)) o.Add(r); break;
                    case RawKind.ButtonUp: if (buttons.Remove(r.Btn)) o.Add(r); break;
                    case RawKind.Move: if (keepMoves) o.Add(r); break;
                    default: o.Add(r); break;
                }
            }
            // Taster/knapper, der stadig er nede, når optagelsen stopper, slippes til sidst
            long t = o.Count > 0 ? o[o.Count - 1].T : 0;
            foreach (int vk in keys) o.Add(new RawEvent { Kind = RawKind.KeyUp, Vk = vk, T = t });
            foreach (var b in buttons)
            {
                var c = Native.Cursor();
                o.Add(new RawEvent { Kind = RawKind.ButtonUp, Btn = b, X = c.X, Y = c.Y, T = t });
            }
            return o;
        }
    }
}
