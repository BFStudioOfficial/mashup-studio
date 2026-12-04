using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace NovaAFK
{
    /// <summary>En profil husker hvilke handlinger der er slået til - fx én pr. spil.</summary>
    public class Profile
    {
        public string Name { get; set; } = "Standard";
        public bool Walk { get; set; } = true;
        public bool Jump { get; set; } = true;
        public bool Camera { get; set; } = true;
        public bool Click { get; set; } = false;
        public bool RandomTiming { get; set; } = true;
    }

    /// <summary>Indstillinger gemt i %AppData%\NovaAFK\settings.json</summary>
    public class AppSettings
    {
        public string Language { get; set; } = null; // null = spørg ved første start
        public double IntervalMinutes { get; set; } = 1;
        public bool Walk { get; set; } = true;
        public bool Jump { get; set; } = true;
        public bool Camera { get; set; } = true;
        public bool Click { get; set; } = false;
        public bool AutoFocus { get; set; } = true;
        public bool RandomTiming { get; set; } = true;
        public bool CloseToTray { get; set; } = true;
        public bool Accepted { get; set; } = false;
        public bool TrayTipShown { get; set; } = false;
        public int AutoStopMinutes { get; set; } = 0;     // 0 = fra
        public bool NotifyOnClose { get; set; } = true;
        public string WebhookUrl { get; set; } = "";
        public uint HotkeyVk { get; set; } = 0x77;        // F8
        public uint HotkeyMods { get; set; } = 0;         // 1=Alt 2=Ctrl 4=Shift
        public string SettingsTab { get; set; } = "actions";
        public bool AutoRejoin { get; set; } = true;
        public bool ShowOverlay { get; set; } = true;

        // v1.4
        public List<Profile> Profiles { get; set; } = new List<Profile>();
        public string ActiveProfile { get; set; } = "Standard";
        public bool SmartPause { get; set; } = true;
        public bool LowPower { get; set; } = false;
        public string AfterStop { get; set; } = "none";   // none / roblox / sleep / shutdown
        public string Theme { get; set; } = "violet";
        public double MiniLeft { get; set; } = double.NaN;
        public double MiniTop { get; set; } = double.NaN;

        private static string Dir => DataDir.Path;
        private static string FilePath => Path.Combine(Dir, "settings.json");

        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
        {
            WriteIndented = true,
            NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals
        };

        public static AppSettings Load()
        {
            AppSettings s = null;
            try
            {
                if (File.Exists(FilePath)) s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json);
            }
            catch { }
            s ??= new AppSettings();
            s.IntervalMinutes = Math.Clamp(Math.Round(s.IntervalMinutes), 1, 18);

            // Første gang med profiler: lav "Standard" ud fra det man havde i forvejen
            if (s.Profiles == null) s.Profiles = new List<Profile>();
            if (s.Profiles.Count == 0)
                s.Profiles.Add(new Profile { Name = "Standard", Walk = s.Walk, Jump = s.Jump, Camera = s.Camera, Click = s.Click, RandomTiming = s.RandomTiming });
            if (s.Profiles.Find(p => p.Name == s.ActiveProfile) == null) s.ActiveProfile = s.Profiles[0].Name;
            if (Array.IndexOf(new[] { "none", "roblox", "sleep", "shutdown" }, s.AfterStop) < 0) s.AfterStop = "none";
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
            }
            catch { }
        }

        public Profile Active => Profiles.Find(p => p.Name == ActiveProfile) ?? Profiles[0];

        public ActionOptions ToActionOptions() => new ActionOptions
        {
            Walk = Walk, Jump = Jump, Camera = Camera, Click = Click, AutoFocus = AutoFocus
        };
    }
}
