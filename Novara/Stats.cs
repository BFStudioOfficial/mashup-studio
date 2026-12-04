using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace NovaAFK
{
    public class Session
    {
        public DateTime Start { get; set; }
        public double Seconds { get; set; }
        public int Actions { get; set; }
    }

    /// <summary>Gemmer dine AFK-sessioner i %AppData%\NovaAFK\stats.json</summary>
    public class StatsStore
    {
        public List<Session> Sessions { get; set; } = new List<Session>();
        public int Rejoins { get; set; }
        public Dictionary<string, DateTime> Achievements { get; set; } = new Dictionary<string, DateTime>();

        private static string FilePath => Path.Combine(DataDir.Path, "stats.json");

        public static StatsStore Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonSerializer.Deserialize<StatsStore>(File.ReadAllText(FilePath)) ?? new StatsStore();
            }
            catch { }
            return new StatsStore();
        }

        public void Add(DateTime start, TimeSpan duration, int actions)
        {
            if (duration.TotalSeconds < 5) return; // tæl ikke fejlstarter med
            Sessions.Add(new Session { Start = start, Seconds = Math.Round(duration.TotalSeconds), Actions = actions });
            Save();
        }

        public void Save()
        {
            Achievements ??= new Dictionary<string, DateTime>();
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
            }
            catch { }
        }
    }

    /// <summary>"Start med Windows" via HKCU\...\Run - ingen administrator-rettigheder nødvendige.</summary>
    internal static class Autostart
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string Name = "Novara";
        private const string OldName = "NovaAFK"; // fra før navneskiftet

        public static bool IsEnabled()
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(RunKey);
                return k?.GetValue(Name) != null || k?.GetValue(OldName) != null;
            }
            catch { return false; }
        }

        public static bool Set(bool on)
        {
            try
            {
                using var k = Registry.CurrentUser.CreateSubKey(RunKey);
                k.DeleteValue(OldName, false);
                if (on) k.SetValue(Name, $"\"{Environment.ProcessPath}\" --tray");
                else k.DeleteValue(Name, false);
                return true;
            }
            catch { return false; }
        }
    }

    /// <summary>Data ligger i %AppData%\Novara. Første gang flyttes den gamle NovaAFK-mappe med over.</summary>
    internal static class DataDir
    {
        public static readonly string Path = Init();

        private static string Init()
        {
            string root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string dir = System.IO.Path.Combine(root, "Novara"), old = System.IO.Path.Combine(root, "NovaAFK");
            try
            {
                if (!Directory.Exists(dir) && Directory.Exists(old))
                {
                    try { Directory.Move(old, dir); }
                    catch
                    {
                        Directory.CreateDirectory(dir);
                        foreach (var f in Directory.GetFiles(old)) File.Copy(f, System.IO.Path.Combine(dir, System.IO.Path.GetFileName(f)), false);
                    }
                }
            }
            catch { }
            return dir;
        }
    }
}
