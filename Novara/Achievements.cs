using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace NovaAFK
{
    internal class AchSummary
    {
        public double TotalHours, LongestHours;
        public int Sessions, Rejoins, Streak;
        public long Actions;
    }

    internal class AchDef
    {
        public string Id, Glyph, Unit; // Unit: "h", "days" eller "" (antal)
        public double Target;
        public Func<AchSummary, double> Value;
    }

    internal static class Achievements
    {
        public static readonly AchDef[] All =
        {
            new AchDef { Id = "first",      Glyph = "", Unit = "",     Target = 1,     Value = s => s.Sessions },
            new AchDef { Id = "hour1",      Glyph = "", Unit = "h",    Target = 1,     Value = s => s.TotalHours },
            new AchDef { Id = "hour10",     Glyph = "", Unit = "h",    Target = 10,    Value = s => s.TotalHours },
            new AchDef { Id = "hour100",    Glyph = "", Unit = "h",    Target = 100,   Value = s => s.TotalHours },
            new AchDef { Id = "night",      Glyph = "", Unit = "h",    Target = 8,     Value = s => s.LongestHours },
            new AchDef { Id = "actions",    Glyph = "", Unit = "",     Target = 10000, Value = s => s.Actions },
            new AchDef { Id = "comeback",   Glyph = "", Unit = "",     Target = 1,     Value = s => s.Rejoins },
            new AchDef { Id = "unkickable", Glyph = "", Unit = "",     Target = 5,     Value = s => s.Rejoins },
            new AchDef { Id = "streak",     Glyph = "", Unit = "days", Target = 7,     Value = s => s.Streak },
        };

        public static AchSummary Summarize(IList<Session> sessions, int rejoins)
        {
            var s = new AchSummary { Sessions = sessions.Count, Rejoins = rejoins };
            foreach (var x in sessions)
            {
                s.TotalHours += x.Seconds / 3600;
                s.LongestHours = Math.Max(s.LongestHours, x.Seconds / 3600);
                s.Actions += x.Actions;
            }

            // Længste række dage i træk med mindst én session
            var days = sessions.Select(x => x.Start.Date).Distinct().OrderBy(d => d).ToList();
            int run = 0;
            for (int i = 0; i < days.Count; i++)
            {
                run = i > 0 && (days[i] - days[i - 1]).TotalDays == 1 ? run + 1 : 1;
                s.Streak = Math.Max(s.Streak, run);
            }
            return s;
        }

        public static string Progress(AchDef d, double value)
        {
            var c = new CultureInfo(Loc.Lang == "da" ? "da-DK" : "en-US");
            value = Math.Min(value, d.Target);
            switch (d.Unit)
            {
                case "h": return $"{value.ToString("0.#", c)} / {d.Target.ToString("0", c)} {Loc.T("unit.h")}";
                case "days": return $"{(int)value} / {d.Target} {Loc.T("unit.days")}";
                default: return $"{((long)value).ToString("N0", c)} / {d.Target.ToString("N0", c)}";
            }
        }
    }
}
