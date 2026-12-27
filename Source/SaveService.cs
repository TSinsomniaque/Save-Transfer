using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace SaveTransfer
{
    public enum SaveKind
    {
        Runner,     // a runner's live saves folder: can be read and replaced
        Snapshot,   // a copy kept by a launcher (VIctory Suspect "After playing"…): read only
        Zip,        // a save in a zip (AmericasLauncher, a friend, the community): read only
        Installation, // Visible before the first save, never a transfer target.
    }

    /// <summary>One save the player can pick.</summary>
    public sealed class SaveLocation
    {
        public string Name { get; set; }
        public string Path { get; set; }
        public SaveKind Kind { get; set; }
        public bool IsShared { get; set; }
        public SaveSummary Summary { get; set; } = new SaveSummary();
        public string Tag { get; set; } = "";
        public bool Manual { get; set; }

        public bool CanBeDestination => Kind == SaveKind.Runner && !IsShared;
        public bool HasSlots => Summary.Slots > 0;
        public bool HasTag => Tag.Length > 0;

        /// <summary>The game's title ID (the folder above "saves"), or "" when unknown.</summary>
        public string TitleId
        {
            get
            {
                if (Kind == SaveKind.Zip) return "";
                var parent = Directory.GetParent(Path)?.Name ?? "";
                return parent.Length == 8 && parent.All(Uri.IsHexDigit) ? parent : "";
            }
        }

        public string Detail
        {
            get
            {
                if (Kind == SaveKind.Installation) return "Crée une première save puis actualise";
                var s = Summary;
                if (s.Slots > 0)
                {
                    var parts = new List<string> { SaveReader.FormatProgress(s.Progress) };
                    if (s.Mission.Length > 0) parts.Add(s.Mission);
                    if (s.SavedAt.HasValue) parts.Add(When(s.SavedAt.Value));
                    return string.Join("  ·  ", parts);
                }
                if (s.Files == 0) return "Vide : pas encore de save";
                return s.Files + (s.Files > 1 ? " fichiers" : " fichier") + (s.LastWrite.HasValue ? "  ·  " + When(s.LastWrite.Value) : "");
            }
        }

        public string Where
        {
            get
            {
                if (Kind == SaveKind.Installation) return Path;
                var kind = Kind == SaveKind.Zip ? "Zip" : Kind == SaveKind.Snapshot ? "Copie gardée par le launcher" : IsShared ? "Saves partagées" : "Runner";
                return kind + "  ·  " + Path;
            }
        }

        private static string When(DateTime t)
        {
            var today = DateTime.Today;
            if (t.Date == today) return "aujourd'hui à " + t.ToString("HH:mm");
            if (t.Date == today.AddDays(-1)) return "hier à " + t.ToString("HH:mm");
            return "le " + t.ToString("dd/MM/yyyy") + " à " + t.ToString("HH:mm");
        }

        public override string ToString() => Name;
    }

    public sealed class BackupEntry
    {
        public string Zip { get; set; }
        public string Name { get; set; }
        public string Target { get; set; }
        public string From { get; set; }
        public DateTime Date { get; set; }
        public SaveSummary Summary { get; set; }
        public string Title => Name + "  —  " + Date.ToString("dd/MM/yyyy HH:mm:ss");
        public string Detail =>
            (Summary != null && Summary.Slots > 0 ? SaveReader.FormatProgress(Summary.Progress) + (Summary.Mission.Length > 0 ? "  ·  " + Summary.Mission : "") + "  ·  " : "")
            + "Remise dans : " + Target;
    }

    public static class SaveService
    {
        public static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        public static string AppHome => System.IO.Path.Combine(LocalAppData, "SaveTransfer");
        public static string BackupsDir => System.IO.Path.Combine(AppHome, "backups");

        // The game and the runners: a save must not change while one of them runs.
        public static readonly string[] GameProcesses =
        {
            "game_scarlett_master", "vodka", "vodka-launcher", "darner", "victory", "victory-amd",
            "larp", "larp-launcher", "larp-znver5", "larp-alderlake", "MiniXS", "foxhound", "coroq-engine", "dagorhir", "shadder", "qfv", "larp-rtx", "mothercore",
            "shiraz", "pegasusvi", "rafx-nvidia", "victory-xmem", "victory-ma", "larpception", "revictory",
        };

        public static SaveLocation Describe(string path, string name, SaveKind kind)
        {
            var loc = new SaveLocation { Name = name, Path = path, Kind = kind };
            if (kind == SaveKind.Zip)
            {
                loc.Summary = SaveReader.ReadZip(path);
                return loc;
            }
            try { loc.IsShared = (new DirectoryInfo(path).Attributes & FileAttributes.ReparsePoint) != 0; }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            loc.Summary = SaveReader.Read(path);
            return loc;
        }

        /// <summary>
        /// Turns a folder picked by hand into its "saves" folder. Only a folder named "saves" is accepted,
        /// so a transfer can never replace a random folder such as Documents.
        /// </summary>
        public static string ResolvePicked(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return null;
            var start = new DirectoryInfo(folder);
            if (start.Name.Equals("saves", StringComparison.OrdinalIgnoreCase)) return start.FullName;
            if (start.Parent == null) return null;
            // Keep manual lookup bounded and require a unique match.
            var queue = new Queue<(DirectoryInfo dir, int depth)>();
            queue.Enqueue((start, 0));
            string match = null;
            int budget = 512;
            try
            {
                while (queue.Count > 0)
                {
                    var (dir, depth) = queue.Dequeue();
                    foreach (var child in dir.EnumerateDirectories())
                    {
                        if (--budget < 0) return null;
                        if ((child.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        var name = child.Name.ToLowerInvariant();
                        if (name == "saves")
                        {
                            if (depth > 0 && !(dir.Name.Length == 8 && dir.Name.All(Uri.IsHexDigit))
                                && !File.Exists(Path.Combine(dir.FullName, "dagorhir.exe"))) continue;
                            if (match != null) return null;
                            match = child.FullName;
                        }
                        else if (depth < 5 && !name.Contains("backup") && !name.StartsWith("saves")
                            && !name.Contains("cache") && !name.StartsWith(".") && name != "node_modules"
                            && name != "logs" && name != "assets" && name != "game")
                            queue.Enqueue((child, depth + 1));
                    }
                }
                return match;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            return null;
        }

        // ---------- Checks ----------

        /// <summary>The check run before a save changes. Tests replace it so they work while the player's game is open.</summary>
        public static Func<string> GameCheck = RunningGame;

        public static string RunningGame()
        {
            foreach (var name in GameProcesses)
            {
                var p = Process.GetProcessesByName(name);
                try { if (p.Length > 0) return name + ".exe"; }
                finally { foreach (var x in p) x.Dispose(); }
            }
            return null;
        }

        /// <summary>Returns a problem in plain words, or null when the transfer can go ahead.</summary>
        public static string Problem(SaveLocation from, SaveLocation to)
        {
            if (from == null) return "Choisis la save de départ.";
            if (to == null) return "Choisis la save d'arrivée.";
            if (from.Kind == SaveKind.Installation || to.Kind == SaveKind.Installation)
                return "LMB est installé. Crée une sauvegarde dans le jeu, ferme-le puis clique sur Actualiser.";
            if (!to.CanBeDestination) return "La save d'arrivée doit être le dossier d'un runner.";
            var fromExists = from.Kind == SaveKind.Zip ? File.Exists(from.Path) : Directory.Exists(from.Path);
            if (!fromExists) return "La save de départ n'existe plus. Actualise la liste.";
            if (!Directory.Exists(to.Path)) return "Le dossier d'arrivée n'existe plus. Lance le runner une fois pour le créer, puis actualise.";
            var a = Normalize(from.Path) + "\\";
            var b = Normalize(to.Path) + "\\";
            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return "Les deux saves sont le même dossier.";
            if (a.StartsWith(b, StringComparison.OrdinalIgnoreCase) || b.StartsWith(a, StringComparison.OrdinalIgnoreCase))
                return "Un dossier est à l'intérieur de l'autre.";
            if (IsReparsePoint(to.Path))
                return "La save d'arrivée est en « saves partagées » dans AmericasLauncher. Désactive le partage là-bas d'abord.";
            var source = from.Kind == SaveKind.Zip ? SaveReader.ReadZip(from.Path) : SaveReader.Read(from.Path);
            if (source.Files == 0) return "La save de départ est vide : il n'y a rien à transférer.";
            if (from.Kind == SaveKind.Zip && !source.HasGameFiles) return "Ce zip ne contient pas de save du jeu.";
            if (source.HasProgramFiles) return "Ce zip contient un programme (.exe, .dll, script…) : refusé par sécurité.";
            return null;
        }

        // ---------- Transfer, backup, restore ----------

        /// <summary>Backs the destination up, then replaces it with a copy of the source. Returns the backup (or null if the destination was empty).</summary>
        public static BackupEntry Transfer(SaveLocation from, SaveLocation to, Action<string> status)
        {
            var problem = Problem(from, to);
            if (problem != null) throw new InvalidOperationException(problem);
            var game = GameCheck();
            if (game != null) throw new InvalidOperationException("Ferme le jeu d'abord (" + game + " est ouvert).");

            BackupEntry backup = null;
            if (CountFiles(to.Path) > 0)
            {
                status("Copie de secours de « " + to.Name + " »…");
                backup = Backup(to.Path, to.Name, from.Path);
            }

            status("Copie de la save…");
            var staged = to.Path + ".transfer-new";
            DeleteDir(staged);
            int expected;
            if (from.Kind == SaveKind.Zip)
                expected = ExtractSave(from.Path, staged);
            else
            {
                CopyDir(from.Path, staged);
                expected = CountFiles(from.Path);
            }
            if (CountFiles(staged) != expected)
            {
                DeleteDir(staged);
                throw new IOException("La copie est incomplète. Rien n'a été changé.");
            }
            Swap(to.Path, staged);
            return backup;
        }

        /// <summary>Extracts a save zip into a new folder. A "saves/" top folder in the zip is dropped. Returns the file count.</summary>
        private static int ExtractSave(string zip, string staged)
        {
            var temp = staged + "-zip";
            DeleteDir(temp);
            Directory.CreateDirectory(temp);
            try
            {
                ZipFile.ExtractToDirectory(zip, temp);   // refuses entries that would land outside the folder
                var root = temp;
                var dirs = Directory.GetDirectories(temp);
                if (Directory.GetFiles(temp).Length == 0 && dirs.Length == 1
                    && string.Equals(System.IO.Path.GetFileName(dirs[0]), "saves", StringComparison.OrdinalIgnoreCase))
                    root = dirs[0];
                Directory.Move(root, staged);
                return CountFiles(staged);
            }
            finally
            {
                DeleteDir(temp);
            }
        }

        public static void Restore(BackupEntry entry, Action<string> status)
        {
            var game = GameCheck();
            if (game != null) throw new InvalidOperationException("Ferme le jeu d'abord (" + game + " est ouvert).");
            if (!File.Exists(entry.Zip)) throw new FileNotFoundException("Cette copie de secours n'existe plus.");
            var parent = Directory.GetParent(entry.Target);
            if (parent == null || !parent.Exists) throw new DirectoryNotFoundException("Le dossier du runner n'existe plus : " + entry.Target);
            if (Directory.Exists(entry.Target) && IsReparsePoint(entry.Target))
                throw new InvalidOperationException("Ce dossier est en « saves partagées » dans AmericasLauncher. Désactive le partage là-bas d'abord.");

            // The restore can be undone too: the current saves get their own backup first.
            if (Directory.Exists(entry.Target) && CountFiles(entry.Target) > 0)
            {
                status("Copie de secours de la save actuelle…");
                Backup(entry.Target, entry.Name + " (avant restauration)", entry.Zip);
            }

            status("Restauration…");
            var staged = entry.Target + ".transfer-new";
            DeleteDir(staged);
            ExtractSave(entry.Zip, staged);
            Swap(entry.Target, staged);
        }

        private static BackupEntry Backup(string saves, string name, string from)
        {
            Directory.CreateDirectory(BackupsDir);
            var date = DateTime.Now;
            var stem = date.ToString("yyyy-MM-dd_HH-mm-ss") + "_" + SafeName(name);
            var zip = System.IO.Path.Combine(BackupsDir, stem + ".zip");
            for (var n = 2; File.Exists(zip); n++) zip = System.IO.Path.Combine(BackupsDir, stem + "-" + n + ".zip");

            ZipFile.CreateFromDirectory(saves, zip, CompressionLevel.Optimal, false);
            bool verified;
            using (var archive = ZipFile.OpenRead(zip))
                verified = archive.Entries.Count(e => !e.FullName.EndsWith("/", StringComparison.Ordinal)) == CountFiles(saves);
            if (!verified)
            {
                File.Delete(zip);
                throw new IOException("La copie de secours n'a pas pu être vérifiée. Rien n'a été changé.");
            }

            var meta = new StringBuilder()
                .AppendLine("name=" + name)
                .AppendLine("target=" + saves)
                .AppendLine("from=" + from)
                .AppendLine("date=" + date.ToString("o"))
                .ToString();
            File.WriteAllText(System.IO.Path.ChangeExtension(zip, ".txt"), meta, Encoding.UTF8);
            return ReadBackup(zip);
        }

        public static List<BackupEntry> Backups()
        {
            var list = new List<BackupEntry>();
            try
            {
                if (!Directory.Exists(BackupsDir)) return list;
                foreach (var zip in Directory.EnumerateFiles(BackupsDir, "*.zip"))
                    if (ReadBackup(zip) is BackupEntry b) list.Add(b);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            return list.OrderByDescending(b => b.Date).ToList();
        }

        private static BackupEntry ReadBackup(string zip)
        {
            var metaFile = System.IO.Path.ChangeExtension(zip, ".txt");
            if (!File.Exists(metaFile)) return null;
            var meta = File.ReadAllLines(metaFile)
                .Select(l => l.Split(new[] { '=' }, 2)).Where(p => p.Length == 2)
                .GroupBy(p => p[0]).ToDictionary(g => g.Key, g => g.First()[1]);
            if (!meta.TryGetValue("target", out var target)) return null;
            meta.TryGetValue("name", out var name);
            meta.TryGetValue("from", out var from);
            DateTime date;
            if (!meta.TryGetValue("date", out var d) || !DateTime.TryParse(d, null, System.Globalization.DateTimeStyles.RoundtripKind, out date))
                date = File.GetLastWriteTime(zip);
            return new BackupEntry { Zip = zip, Name = name ?? "Save", Target = target, From = from, Date = date, Summary = SaveReader.ReadZip(zip) };
        }

        public static void DeleteBackup(BackupEntry entry)
        {
            if (File.Exists(entry.Zip)) File.Delete(entry.Zip);
            var meta = System.IO.Path.ChangeExtension(entry.Zip, ".txt");
            if (File.Exists(meta)) File.Delete(meta);
        }

        // ---------- File helpers ----------

        /// <summary>Puts the staged folder in place of target. If the swap fails, the old folder is put back.</summary>
        private static void Swap(string target, string staged)
        {
            var old = target + ".transfer-old";
            DeleteDir(old);
            var hadTarget = Directory.Exists(target);
            if (hadTarget) Directory.Move(target, old);
            try
            {
                Directory.Move(staged, target);
            }
            catch
            {
                if (hadTarget && !Directory.Exists(target)) Directory.Move(old, target);
                DeleteDir(staged);
                throw;
            }
            try { DeleteDir(old); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }

        private static void CopyDir(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (var file in Directory.GetFiles(from))
                File.Copy(file, System.IO.Path.Combine(to, System.IO.Path.GetFileName(file)), true);
            foreach (var dir in Directory.GetDirectories(from))
                CopyDir(dir, System.IO.Path.Combine(to, System.IO.Path.GetFileName(dir)));
        }

        private static void DeleteDir(string dir)
        {
            if (!Directory.Exists(dir)) return;
            foreach (var file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(dir, true);
        }

        public static int CountFiles(string dir)
        {
            try { return Directory.Exists(dir) ? Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Count() : 0; }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return 0; }
        }

        public static bool IsReparsePoint(string dir)
        {
            try { return (new DirectoryInfo(dir).Attributes & FileAttributes.ReparsePoint) != 0; }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return false; }
        }

        public static string Normalize(string path) => System.IO.Path.GetFullPath(path).TrimEnd('\\', '/');

        private static string SafeName(string name)
        {
            var invalid = System.IO.Path.GetInvalidFileNameChars();
            var clean = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
            return clean.Length > 40 ? clean.Substring(0, 40) : clean;
        }
    }
}
