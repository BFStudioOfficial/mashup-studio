using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Clickara
{
    /// <summary>Indstillinger, punkter og gemte sæt i %AppData%\Clickara - simple tekstfiler.</summary>
    internal sealed class Store
    {
        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Clickara");
        private static readonly string SettingsPath = Path.Combine(Dir, "settings.ini");
        private static readonly string StepsPath = Path.Combine(Dir, "spots.txt");
        private static readonly string PresetDir = Path.Combine(Dir, "presets");

        private readonly Dictionary<string, string> _v = new Dictionary<string, string>
        {
            ["mode"] = "spots",
            ["repeat"] = "",
            ["human"] = "1",
            ["smart"] = "1",
            ["interval"] = "100",
            ["button"] = "Left",
            ["limit"] = "",
            ["afk"] = "0",
            ["afkMin"] = "10",
            ["afkAction"] = "jump",
            ["tip"] = "0",
            ["lang"] = "",      // tom = spørg ved første start
            ["accepted"] = "0",
        };

        public string this[string key]
        {
            get => _v.TryGetValue(key, out var s) ? s : "";
            set { _v[key] = value ?? ""; Save(); }
        }

        public bool Flag(string key) => this[key] == "1";
        public void SetFlag(string key, bool on) => this[key] = on ? "1" : "0";

        public int Int(string key, int fallback) =>
            int.TryParse(this[key], NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : fallback;

        public Store()
        {
            try
            {
                foreach (var line in File.ReadAllLines(SettingsPath))
                {
                    int i = line.IndexOf('=');
                    if (i > 0) _v[line.Substring(0, i)] = line.Substring(i + 1);
                }
            }
            catch { }
        }

        private void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllLines(SettingsPath, _v.Select(kv => kv.Key + "=" + kv.Value));
            }
            catch { }
        }

        // ---------- Punkter ----------

        private static List<Step> ReadSteps(string path)
        {
            try { return File.ReadAllLines(path).Select(Step.Parse).Where(s => s != null).ToList(); }
            catch { return new List<Step>(); }
        }

        private static void WriteSteps(string path, IEnumerable<Step> steps)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllLines(path, steps.Select(s => s.ToString()));
            }
            catch { }
        }

        public List<Step> LoadSteps() => ReadSteps(StepsPath);
        public void SaveSteps(IEnumerable<Step> steps) => WriteSteps(StepsPath, steps);

        // ---------- Gemte sæt ----------

        private static string PresetPath(string name) => Path.Combine(PresetDir, Safe(name) + ".txt");

        private static string Safe(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Trim();
        }

        public List<string> Presets()
        {
            try
            {
                return Directory.Exists(PresetDir)
                    ? Directory.GetFiles(PresetDir, "*.txt").OrderBy(File.GetCreationTimeUtc).Select(Path.GetFileNameWithoutExtension).ToList()
                    : new List<string>();
            }
            catch { return new List<string>(); }
        }

        public void SavePreset(string name, IEnumerable<Step> steps) => WriteSteps(PresetPath(name), steps);
        public List<Step> LoadPreset(string name) => ReadSteps(PresetPath(name));
        public void DeletePreset(string name) { try { File.Delete(PresetPath(name)); } catch { } }
        public static bool ValidName(string name) => Safe(name ?? "").Length > 0;
    }
}
