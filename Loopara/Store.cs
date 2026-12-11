using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Loopara
{
    /// <summary>Indstillinger, den aktuelle makro og gemte makroer i %AppData%\Loopara - simple tekstfiler.</summary>
    internal sealed class Store
    {
        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Loopara");
        private static readonly string SettingsPath = Path.Combine(Dir, "settings.ini");
        private static readonly string MacroPath = Path.Combine(Dir, "macro.txt");
        private static readonly string SavedDir = Path.Combine(Dir, "macros");

        private readonly Dictionary<string, string> _v = new Dictionary<string, string>
        {
            ["repeat"] = "1",
            ["speed"] = "1",
            ["moves"] = "1",
            ["human"] = "0",
            ["smart"] = "1",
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

        // ---------- Makroer ----------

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

        public List<Step> LoadMacro() => ReadSteps(MacroPath);
        public void SaveMacro(IEnumerable<Step> steps) => WriteSteps(MacroPath, steps);

        private static string SavedPath(string name) => Path.Combine(SavedDir, Safe(name) + ".txt");

        private static string Safe(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Trim();
        }

        public List<string> Saved()
        {
            try
            {
                return Directory.Exists(SavedDir)
                    ? Directory.GetFiles(SavedDir, "*.txt").OrderBy(File.GetCreationTimeUtc).Select(Path.GetFileNameWithoutExtension).ToList()
                    : new List<string>();
            }
            catch { return new List<string>(); }
        }

        public void SaveAs(string name, IEnumerable<Step> steps) => WriteSteps(SavedPath(name), steps);
        public List<Step> Load(string name) => ReadSteps(SavedPath(name));
        public void Delete(string name) { try { File.Delete(SavedPath(name)); } catch { } }
        public static bool ValidName(string name) => Safe(name ?? "").Length > 0;
    }
}
