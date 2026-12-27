using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace SaveTransfer
{
    /// <summary>What the game wrote in a saves folder: how far the story is, the last mission and when.</summary>
    public sealed class SaveSummary
    {
        public int Slots { get; set; }
        public double Progress { get; set; }          // 0..1, the best slot
        public string Mission { get; set; } = "";     // title of the newest slot
        public DateTime? SavedAt { get; set; }        // local time of the newest slot
        public int Files { get; set; }
        public DateTime? LastWrite { get; set; }
        public bool HasGameFiles { get; set; }        // SARC slots, Player or settings containers
        public bool HasProgramFiles { get; set; }     // an .exe, .dll, script… : never part of a save
    }

    /// <summary>
    /// Reads the save headers. Layout: saves\USER\PROFILE\CONTAINER~hash\vN\{0,1,manifest}. SARC0000..SARC0015 are the
    /// slots (SARC0015 the autosave). File "1" of the newest vN is a 296-byte header: Unix time at 16 (int64),
    /// story progress at 24 (uint32 fraction of the story), slot title at 36 (UTF-16). Only reads, never writes.
    /// </summary>
    public static class SaveReader
    {
        private const int HeaderSize = 296;

        public static SaveSummary Read(string saves)
        {
            var summary = new SaveSummary();
            var slots = new List<Slot>();
            try
            {
                var files = new DirectoryInfo(saves).EnumerateFiles("*", SearchOption.AllDirectories).ToList();
                summary.Files = files.Count;
                if (files.Count > 0) summary.LastWrite = files.Max(f => f.LastWriteTime);

                foreach (var container in Directory.EnumerateDirectories(saves, "*~*", SearchOption.AllDirectories))
                {
                    // "*~*" also matches Windows short names (LONGNA~1): check the real name.
                    var name = Path.GetFileName(container);
                    if (name.IndexOf('~') < 0) continue;
                    summary.HasGameFiles = true;
                    if (!name.StartsWith("SARC", StringComparison.OrdinalIgnoreCase)) continue;
                    var newest = Directory.EnumerateDirectories(container, "v*")
                        .Select(d => new { Dir = d, V = Version(Path.GetFileName(d)) })
                        .Where(x => x.V >= 0).OrderByDescending(x => x.V).FirstOrDefault();
                    if (newest == null) continue;
                    var header = Path.Combine(newest.Dir, "1");
                    if (!File.Exists(header) || new FileInfo(header).Length != HeaderSize) continue;
                    var slot = Parse(File.ReadAllBytes(header), File.GetLastWriteTimeUtc(header));
                    if (slot != null) slots.Add(slot);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            return Fill(summary, slots);
        }

        /// <summary>The same summary for a zip of a save (with or without a "saves/" top folder).</summary>
        public static SaveSummary ReadZip(string zipPath)
        {
            var summary = new SaveSummary();
            var slots = new List<Slot>();
            try
            {
                using (var zip = ZipFile.OpenRead(zipPath))
                {
                    var best = new Dictionary<string, Tuple<int, ZipArchiveEntry>>(StringComparer.OrdinalIgnoreCase);
                    foreach (var entry in zip.Entries)
                    {
                        var path = entry.FullName.Replace('\\', '/');
                        if (path.EndsWith("/", StringComparison.Ordinal)) continue;
                        summary.Files++;
                        if (IsProgram(path)) summary.HasProgramFiles = true;
                        var when = entry.LastWriteTime.LocalDateTime;
                        if (!summary.LastWrite.HasValue || when > summary.LastWrite) summary.LastWrite = when;
                        var parts = path.Split('/');
                        if (parts.Any(p => p.Contains("~"))) summary.HasGameFiles = true;
                        if (parts.Length < 3 || parts[parts.Length - 1] != "1") continue;
                        var container = parts[parts.Length - 3];
                        if (!container.StartsWith("SARC", StringComparison.OrdinalIgnoreCase)) continue;
                        var v = Version(parts[parts.Length - 2]);
                        if (v < 0) continue;
                        var key = string.Join("/", parts.Take(parts.Length - 2));
                        if (!best.TryGetValue(key, out var have) || v > have.Item1) best[key] = Tuple.Create(v, entry);
                    }
                    foreach (var pair in best.Values)
                    {
                        var entry = pair.Item2;
                        if (entry.Length != HeaderSize) continue;
                        var data = new byte[HeaderSize];
                        using (var s = entry.Open())
                        {
                            var read = 0;
                            while (read < HeaderSize) { var n = s.Read(data, read, HeaderSize - read); if (n == 0) break; read += n; }
                            if (read != HeaderSize) continue;
                        }
                        var slot = Parse(data, entry.LastWriteTime.UtcDateTime);
                        if (slot != null) slots.Add(slot);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException) { }
            return Fill(summary, slots);
        }

        private sealed class Slot
        {
            public DateTime SavedUtc;
            public double Progress;
            public string Title;
        }

        private static Slot Parse(byte[] data, DateTime fileTimeUtc)
        {
            if (data.Length != HeaderSize) return null;
            var seconds = BitConverter.ToInt64(data, 16);
            DateTime saved;
            try { saved = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(seconds); }
            catch (ArgumentOutOfRangeException) { saved = fileTimeUtc; }
            if (saved.Year < 2020 || saved > DateTime.UtcNow.AddDays(1)) saved = fileTimeUtc;

            var progress = BitConverter.ToUInt32(data, 24) / 4294967296.0;
            var title = Encoding.Unicode.GetString(data, 36, HeaderSize - 36);
            var nul = title.IndexOf('\0');
            if (nul >= 0) title = title.Substring(0, nul);
            title = title.Trim();
            foreach (var prefix in new[] { "(Autosave)", "(Auto)" })
                if (title.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) { title = title.Substring(prefix.Length).Trim(); break; }
            return new Slot { SavedUtc = saved, Progress = progress, Title = title };
        }

        private static SaveSummary Fill(SaveSummary summary, List<Slot> slots)
        {
            summary.Slots = slots.Count;
            if (slots.Count == 0) return summary;
            var latest = slots.OrderByDescending(s => s.SavedUtc).First();
            summary.Progress = slots.Max(s => s.Progress);
            summary.Mission = latest.Title;
            summary.SavedAt = latest.SavedUtc.ToLocalTime();
            return summary;
        }

        private static readonly string[] ProgramExtensions =
        {
            ".exe", ".dll", ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".msi", ".msp",
            ".scr", ".com", ".pif", ".lnk", ".jar", ".hta", ".cpl", ".sys", ".reg", ".py", ".sh",
        };

        private static bool IsProgram(string path)
        {
            var ext = Path.GetExtension(path);
            return ext.Length > 0 && ProgramExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase);
        }

        private static int Version(string name)
        {
            if (name.Length < 2 || (name[0] != 'v' && name[0] != 'V')) return -1;
            return int.TryParse(name.Substring(1), out var v) ? v : -1;
        }

        public static string FormatProgress(double p) =>
            p >= 0.9995 ? "100 %" : (p * 100).ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")) + " %";
    }
}
