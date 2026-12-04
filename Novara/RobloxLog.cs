using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace NovaAFK
{
    public enum LogEventKind { Joined, Kicked, Left }

    public class LogEvent
    {
        public LogEventKind Kind;
        public int Code;       // grund-kode ved Kicked (fx 278 = inaktiv)
        public long PlaceId;   // ved Joined
    }

    /// <summary>
    /// Læser Roblox' egen logfil (%LOCALAPPDATA%\Roblox\logs) for at se,
    /// hvilket spil du er i, og om du bliver smidt ud.
    /// Den læser kun – den ændrer ingenting.
    /// </summary>
    internal class RobloxLogWatcher
    {
        private static readonly Regex JoinRx = new Regex(@"! Joining game '[0-9a-fA-F\-]+' place (\d+)", RegexOptions.Compiled);
        private static readonly Regex KickRx = new Regex(@"disconnect reason to (\d+)", RegexOptions.Compiled);

        private string _file;
        private long _pos;

        /// <summary>Det spil du sidst joinede (bruges til at joine igen).</summary>
        public long LastPlaceId { get; private set; }

        public List<LogEvent> Poll()
        {
            var events = new List<LogEvent>();
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "logs");
                if (!Directory.Exists(dir)) return events;

                var newest = new DirectoryInfo(dir).GetFiles("*Player*.log")
                    .OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
                if (newest == null) return events;

                if (newest.FullName != _file)
                {
                    bool firstTime = _file == null;
                    _file = newest.FullName;
                    _pos = 0;
                    var found = Read();
                    // Første gang læses den gamle historik kun for at finde spillet - ingen beskeder for gamle ting.
                    if (!firstTime) events.AddRange(found);
                }
                else
                {
                    events.AddRange(Read());
                }
            }
            catch { }
            return events;
        }

        private List<LogEvent> Read()
        {
            var events = new List<LogEvent>();
            using (var fs = new FileStream(_file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (fs.Length < _pos) _pos = 0;
                if (fs.Length == _pos) return events;
                fs.Seek(_pos, SeekOrigin.Begin);
                var buffer = new byte[fs.Length - _pos];
                int read = 0;
                while (read < buffer.Length)
                {
                    int n = fs.Read(buffer, read, buffer.Length - read);
                    if (n <= 0) break;
                    read += n;
                }

                // Kun hele linjer - resten læses næste gang
                int end = Array.LastIndexOf(buffer, (byte)'\n', read - 1);
                if (end < 0) return events;
                _pos += end + 1;
                string text = Encoding.UTF8.GetString(buffer, 0, end + 1);

                foreach (var line in text.Split('\n'))
                {
                    var j = JoinRx.Match(line);
                    if (j.Success)
                    {
                        long.TryParse(j.Groups[1].Value, out long place);
                        LastPlaceId = place;
                        events.Add(new LogEvent { Kind = LogEventKind.Joined, PlaceId = place });
                        continue;
                    }
                    var k = KickRx.Match(line);
                    if (k.Success)
                    {
                        int.TryParse(k.Groups[1].Value, out int code);
                        events.Add(new LogEvent { Kind = LogEventKind.Kicked, Code = code });
                        continue;
                    }
                    if (line.Contains("leaveUGCGameInternal"))
                        events.Add(new LogEvent { Kind = LogEventKind.Left });
                }
            }
            return events;
        }
    }
}
