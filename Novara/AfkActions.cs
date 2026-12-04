using System;
using System.Collections.Generic;
using System.Threading;

namespace NovaAFK
{
    public enum ActionResult { Done, RobloxNotFound, NotFocused, FocusFailed, NoActions, Cancelled }

    public class ActionOptions
    {
        public bool Walk, Jump, Camera, Click, AutoFocus;
    }

    /// <summary>Udfører én lille "jeg er her stadig"-sekvens i Roblox.</summary>
    internal static class AfkActions
    {
        private static readonly Random Rng = new Random();

        public static (ActionResult result, string summary) Perform(ActionOptions o, Func<bool> cancelled)
        {
            if (!(o.Walk || o.Jump || o.Camera || o.Click)) return (ActionResult.NoActions, null);

            IntPtr roblox = Native.FindRoblox();
            if (roblox == IntPtr.Zero) return (ActionResult.RobloxNotFound, null);

            // Kører uafbrudt: hent Roblox frem én gang og bliv der (ingen skift frem og tilbage)
            if (Native.GetForegroundWindow() != roblox)
            {
                if (!o.AutoFocus) return (ActionResult.NotFocused, null);
                bool wasMinimized = Native.IsIconic(roblox);
                if (!Native.ForceForeground(roblox)) return (ActionResult.FocusFailed, null);
                Thread.Sleep(wasMinimized ? 700 : 250);
            }

            // Send kun taster, mens Roblox faktisk er i fokus - aldrig ind i et andet program.
            bool Ok() => !cancelled() && Native.GetForegroundWindow() == roblox;
            var done = new List<string>();

            // Hver Hold() slipper selv sin tast igen. Vi kalder ikke ReleaseAll her, for hvis du selv
            // holder W nede (smart pause), ville det slippe DIN tast.
            {
                if (o.Walk && Ok())
                {
                    bool forward = Rng.Next(2) == 0;
                    ushort first = forward ? Native.SC_W : Native.SC_A;
                    ushort second = forward ? Native.SC_S : Native.SC_D;
                    int ms = Rng.Next(180, 380);
                    Native.Hold(first, ms);
                    Thread.Sleep(Rng.Next(90, 180));
                    if (Ok()) Native.Hold(second, ms); // gå tilbage til cirka samme sted
                    done.Add("Gå");
                    Thread.Sleep(150);
                }
                if (o.Jump && Ok())
                {
                    Native.Hold(Native.SC_SPACE, 90);
                    Thread.Sleep(500);
                    if (Rng.Next(2) == 0 && Ok()) { Native.Hold(Native.SC_SPACE, 90); Thread.Sleep(450); }
                    done.Add("Hop");
                }
                if (o.Camera && Ok())
                {
                    int ms = Rng.Next(120, 240);
                    Native.Hold(Native.SC_LEFT, ms, true);
                    Thread.Sleep(100);
                    if (Ok()) Native.Hold(Native.SC_RIGHT, ms, true);
                    done.Add("Kamera");
                    Thread.Sleep(120);
                }
                if (o.Click && Ok())
                {
                    if (Native.CursorInside(roblox)) { Native.Click(); done.Add("Klik"); }
                    else done.Add("Klik sprunget over");
                }
            }

            if (done.Count == 0) return (cancelled() ? ActionResult.Cancelled : ActionResult.FocusFailed, null);
            return (ActionResult.Done, string.Join(" · ", done));
        }
    }
}
