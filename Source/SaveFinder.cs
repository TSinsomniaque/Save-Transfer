using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SaveTransfer
{
    /// <summary>
    /// Finds every save on the PC. The quick search (a second or less) looks where runners put their saves, at what the
    /// launchers and runners say in their settings, at running programs and shortcuts. The deep search walks every
    /// local drive once in the background and remembers what it found.
    /// </summary>
    public static class SaveFinder
    {
        private static string LocalAppData => SaveService.LocalAppData;
        private static string RoamingAppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        private static string CacheFile => Path.Combine(SaveService.AppHome, "deep-search-v16.txt");

        // Runner folders (taken from AmericasLauncher). Each holds data\TITLE_ID\saves.
        private static readonly Dictionary<string, string> KnownFolders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "bandaid", "bandaid" },
            { "clancy-larp", "clancy-larp" },
            { "cnf", "CNF" },
            { "dagorhir", "Dagorhir" },
            { "dilih-stable", "DropItLikeItsHot" },
            { "dropitlikeitshot", "DropItLikeItsHot" },
            { "foxhound", "foxhound" },
            { "funk-larp", "funk-larp" },
            { "hyphen", "hyphen" },
            { "jaxe", "JAXE" },
            { "kaixabank", "Kaixabank" },
            { "larp-rtx", "LarpRTX" },
            { "larpception", "LarpCeption" },
            { "larpcity", "larpcity" },
            { "larprtx", "LarpRTX" },
            { "leila", "Leila" },
            { "leonida", "Project Echidna" },
            { "luna", "Luna" },
            { "mandy", "mandy" },
            { "miranda", "Miranda" },
            { "mothercore", "mothercore" },
            { "mythical - larp", "mythical - larp" },
            { "mythical-larp", "mythical - larp" },
            { "oceandrive", "OceanDrive" },
            { "pegasusvi", "PegasusVI" },
            { "project echidna", "Project Echidna" },
            { "project-echidna", "Project Echidna" },
            { "project-luna", "Luna" },
            { "projectechidna", "Project Echidna" },
            { "qfv", "qfv" },
            { "rafx nvidia", "RAFx NVIDIA" },
            { "rafx-nvidia", "RAFx NVIDIA" },
            { "rafxnvidia", "RAFx NVIDIA" },
            { "rafxvictory", "RAFx NVIDIA" },
            { "revictory", "ReVIctory" },
            { "revive", "ReVIve" },
            { "shadder", "SHADDER" },
            { "shiraz", "Shiraz" },
            { "tequila", "tequila" },
            { "valkyrie", "Valkyrie" },
            { "vertex", "Vertex" },
            { "vicebar", "ViceBar" },
            { "vicious cycle", "VIcious Cycle" },
            { "vicious-cycle", "VIcious Cycle" },
            { "viciouscycle", "VIcious Cycle" },
            { "victory-fork", "hyphen" },
            { "victory-lowmem", "victory-lowmem" },
            { "victory-ma", "VIctory-MA" },
            { "victory-rtx3050-4gb", "VIctory-RTX3050-4gb" },
            { "victory-xmem", "VIctory-xmem" },
            { "vigilante", "VIgilante" },
            { "vividia", "VIvidia" },
            { "whiplash", "Whiplash" },
            { "darner", "Darner" },
            { "victory", "VIctory" },
            { "vodka", "Vodka" },
            { "larp", "Vodka (ancien dossier)" },
            { "vodka-continued", "Vodka Continued" },
            { "CNF-Larp", "Original CNF" },
            { "CNF-Larp-Community", "Larpcity (Community)" },
            { "CNF-Larp-AMD", "Larp-AMD" },
            { "gimzzylarp", "Gimzzy" },
            { "minixs", "MiniXS" },
            { "VIctoryBogdy", "Bogdy" },
            { "coroq", "Coroq" },
            { "VIctorySuspect", "VIctory Suspect" },
            { "larp-more-better", "LMB" },
            { "app.skuza.vodka", "Vodka" },
            { "LMB", "LMB" },
        };

        // A runner's program, to name a folder that is not in the list above.
        private static readonly string[][] RunnerExes =
        {
            new[] { "vodka.exe", "Vodka" }, new[] { "vodka-launcher.exe", "Vodka" }, new[] { "darner.exe", "Darner" },
            new[] { "victory-amd.exe", "VIctory AMD" }, new[] { "victory.exe", "VIctory" }, new[] { "larp.exe", "Larp" },
            new[] { "MiniXS.exe", "MiniXS" }, new[] { "foxhound.exe", "FoxHound" }, new[] { "coroq-engine.exe", "Coroq" },
            new[] { "Foxhound.exe", "FoxHound" },
        };

        private static readonly string[] ProgramNames =
            SaveService.GameProcesses.Concat(new[] { "AmericasLauncher", "Foxhound" })
                .Concat(KnownFolders.Keys).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        // Folders a deep search never enters.
        private static readonly HashSet<string> SkipNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Windows", "$Recycle.Bin", "System Volume Information", "$WinREAgent", "Recovery", "PerfLogs", "Windows.old",
            "MSOCache", "Config.Msi", "OneDriveTemp", "WindowsApps", "node_modules", ".git", ".svn", ".hg", "__pycache__",
            "Packages", "Temp", "INetCache", "CrashDumps", "WinSxS", "Installer", "Package Cache", "shadercache",
            "Microsoft", "NVIDIA Corporation", "AMD", "Intel", "Google", "Mozilla", "Windows Defender", "dotnet",
            ".nuget", ".cargo", ".rustup", ".vscode", "SaveTransfer", "save-backups", "obj",
        };

        private const int MaxDepth = 16;

        private static bool IsLmb(string root) =>
            File.Exists(Path.Combine(root, "larp-launcher.exe")) ||
            (File.Exists(Path.Combine(root, "lmb.toml")) &&
             (File.Exists(Path.Combine(root, "larp.exe")) || File.Exists(Path.Combine(root, "bin", "larp.exe"))));

        // ---------- Quick search ----------

        public static List<SaveLocation> Find(bool includeRemembered = true)
        {
            var c = new Collector();

            // 1. Where the runners keep their saves, in Local and Roaming AppData.
            foreach (var appData in new[] { LocalAppData, RoamingAppData })
            {
                foreach (var known in KnownFolders)
                    c.Root(Path.Combine(appData, known.Key), known.Value);
                foreach (var dir in SafeDirs(appData))
                {
                    c.Root(dir, null);
                    // Programs installed per user: %LOCALAPPDATA%\Programs\<runner>
                    if (string.Equals(Path.GetFileName(dir), "Programs", StringComparison.OrdinalIgnoreCase))
                        foreach (var sub in SafeDirs(dir)) c.Root(sub, null);
                }
            }

            // Portable installs are often extracted without a shortcut.
            foreach (var home in new[] { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Games") })
                foreach (var folder in SafeDirs(home))
                    if (!IsReparse(folder) && (IsLmb(folder) || KnownFolders.ContainsKey(Path.GetFileName(folder))))
                        c.Root(folder, null);

            // 2. Data folders given to the runners through environment variables.
            foreach (var env in new[] { "VICTORY_DATA_DIR", "DARNER_DATA_DIR", "LARP_DATA_DIR", "KOVAK_DATA_DIR", "VICTORY_HOME", "LEONIDA_DATA_DIR", "MIRANDA_HOME" })
            {
                var value = Environment.GetEnvironmentVariable(env);
                if (!string.IsNullOrWhiteSpace(value)) c.Root(value, null, mayBeData: true);
            }

            // 3. Programs running now: a runner or AmericasLauncher started from anywhere.
            foreach (var exe in RunningPrograms()) c.ProgramFolder(exe);

            // 4. Shortcuts on the desktop and in the Start menu that open a runner or AmericasLauncher.
            foreach (var exe in ShortcutTargets()) c.ProgramFolder(exe);

            // 5. AmericasLauncher: its settings, its own saves (zips) and its backups.
            c.AmericasLauncher(Path.Combine(LocalAppData, "AmericasLauncher"));

            // 6. What a deep search found before.
            if (includeRemembered)
                foreach (var line in ReadCache().OrderByDescending(x => x.StartsWith("root|", StringComparison.Ordinal)))
                {
                    if (line.StartsWith("al|", StringComparison.Ordinal)) c.AmericasLauncher(line.Substring(3));
                    else if (line.StartsWith("root|", StringComparison.Ordinal)) c.Root(line.Substring(5), null);
                    else if (line.StartsWith("saves|", StringComparison.Ordinal)) c.Saves(line.Substring(6), null);
                }

            // 7. Paths written in the runners' own settings files (a data folder moved elsewhere, a second copy).
            c.FollowSettingsFiles();

            return c.Result();
        }

        // ---------- Deep search ----------

        public static bool DeepSearchIsStale()
        {
            try { return !File.Exists(CacheFile) || File.GetLastWriteTime(CacheFile) < DateTime.Now.AddHours(-24); }
            catch (Exception) { return true; }
        }

        /// <summary>Walks every local drive (folders only) and remembers the saves folders it finds.</summary>
        public static int DeepSearch(CancellationToken cancel, Action<int> progress)
        {
            var stack = new Stack<Tuple<string, int>>();
            foreach (var drive in DriveInfo.GetDrives())
            {
                try { if ((drive.DriveType == DriveType.Fixed || drive.DriveType == DriveType.Removable) && drive.IsReady) stack.Push(Tuple.Create(drive.RootDirectory.FullName, 0)); }
                catch (IOException) { }
            }

            var found = Scan(stack, cancel, progress);
            Directory.CreateDirectory(SaveService.AppHome);
            File.WriteAllLines(CacheFile, found.Distinct(StringComparer.OrdinalIgnoreCase), Encoding.UTF8);
            return found.Count;
        }

        private static List<string> Scan(Stack<Tuple<string, int>> stack, CancellationToken cancel, Action<int> progress)
        {
            var found = new List<string>();
            var seen = 0;
            while (stack.Count > 0)
            {
                cancel.ThrowIfCancellationRequested();
                var item = stack.Pop();
                var dir = item.Item1;
                if (IsLmb(dir) && !IsExcluded(dir)) found.Add("root|" + dir);
                foreach (var sub in SafeDirs(dir))
                {
                    if (++seen % 2000 == 0) progress(seen);
                    var name = Path.GetFileName(sub);
                    if (SkipNames.Contains(name)) continue;
                    if (IsReparse(sub)) continue;

                    if (string.Equals(name, "saves", StringComparison.OrdinalIgnoreCase))
                    {
                        if (LooksLikeRunnerSaves(sub))
                        {
                            found.Add("saves|" + sub);
                            // ...\<runner>\data\TITLE_ID\saves: remember the runner too, for its copies and settings.
                            var data = Directory.GetParent(sub)?.Parent;
                            if (data != null && string.Equals(data.Name, "data", StringComparison.OrdinalIgnoreCase) && data.Parent != null)
                                found.Add("root|" + data.Parent.FullName);
                        }
                        continue;
                    }
                    if (string.Equals(name, "AmericasLauncher", StringComparison.OrdinalIgnoreCase)
                        && File.Exists(Path.Combine(sub, "config.json")))
                        found.Add("al|" + sub);
                    if (item.Item2 + 1 < MaxDepth) stack.Push(Tuple.Create(sub, item.Item2 + 1));
                }
            }

            progress(seen);
            return found;
        }

        private static IEnumerable<string> ReadCache()
        {
            try { return File.Exists(CacheFile) ? File.ReadAllLines(CacheFile) : new string[0]; }
            catch (Exception) { return new string[0]; }
        }

        // ---------- What counts as a save ----------

        /// <summary>A runner's saves folder: ...\data\TITLE_ID\saves, or a "saves" folder holding the game's containers.</summary>
        private static bool LooksLikeRunnerSaves(string saves)
        {
            if (IsExcluded(saves)) return false;
            var title = Directory.GetParent(saves);
            var data = title?.Parent;
            if (title != null && data != null && IsTitleId(title.Name) && string.Equals(data.Name, "data", StringComparison.OrdinalIgnoreCase))
                return true;
            return HasContainers(saves, 3);
        }

        private static bool IsTitleId(string name) => name.Length == 8 && name.All(Uri.IsHexDigit);

        private static bool HasContainers(string dir, int depth)
        {
            if (depth < 0) return false;
            foreach (var sub in SafeDirs(dir))
            {
                var name = Path.GetFileName(sub);
                if (name.IndexOf('~') > 0 && (name.StartsWith("SARC", StringComparison.OrdinalIgnoreCase)
                    || name.StartsWith("Player", StringComparison.OrdinalIgnoreCase)
                    || name.StartsWith("Settings", StringComparison.OrdinalIgnoreCase)))
                    return true;
                if (HasContainers(sub, depth - 1)) return true;
            }
            return false;
        }

        /// <summary>Folders that hold a save but must never be offered as a runner: backups, work folders of a transfer.</summary>
        private static bool IsExcluded(string path)
        {
            var p = path.Replace('/', '\\') + "\\";
            return p.IndexOf("\\SaveTransfer\\", StringComparison.OrdinalIgnoreCase) >= 0
                || p.IndexOf(".transfer-", StringComparison.OrdinalIgnoreCase) >= 0
                || p.IndexOf("\\save-backups\\", StringComparison.OrdinalIgnoreCase) >= 0
                || p.IndexOf("\\launcher\\saves\\", StringComparison.OrdinalIgnoreCase) >= 0
                || p.IndexOf("\\saves.old\\", StringComparison.OrdinalIgnoreCase) >= 0
                || p.IndexOf("\\saves.replaced\\", StringComparison.OrdinalIgnoreCase) >= 0
                || p.IndexOf("\\saves.before-sharing\\", StringComparison.OrdinalIgnoreCase) >= 0
                || p.IndexOf("\\shared-saves\\", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // ---------- Collecting ----------

        private sealed class Collector
        {
            private readonly List<SaveLocation> _found = new List<SaveLocation>();
            private readonly HashSet<string> _paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            private readonly HashSet<string> _roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            private readonly HashSet<string> _alRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            private readonly HashSet<string> _runnerRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            /// <summary>A runner folder: its data\TITLE_ID\saves folders, and the copies its launcher keeps.</summary>
            public void Root(string root, string name, bool mayBeData = false)
            {
                if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return;
                root = SaveService.Normalize(root);
                var isNew = _roots.Add(root);
                var lmb = IsLmb(root) && !IsExcluded(root);
                var label = lmb ? "LMB · " + Path.GetFileName(root) : name ?? NameOf(root);

                var portable = Path.Combine(root, "saves");
                if (Directory.Exists(portable) && !IsExcluded(portable) &&
                    (File.Exists(Path.Combine(root, "dagorhir.exe")) ||
                     string.Equals(root, Path.Combine(LocalAppData, "dagorhir"), StringComparison.OrdinalIgnoreCase)))
                    Add(portable, "Dagorhir (" + Path.GetFileName(root) + ")", SaveKind.Runner);

                var before = _found.Count;
                var data = Path.Combine(root, "data");
                foreach (var title in SafeDirs(data)) Title(title, label);
                if (mayBeData) foreach (var title in SafeDirs(root)) Title(title, label);
                if (lmb && isNew && !SafeDirs(data).Any(t => IsTitleId(Path.GetFileName(t)) && Directory.Exists(Path.Combine(t, "saves"))))
                {
                    if (_paths.Add(root))
                        _found.Add(new SaveLocation { Name = label, Path = root, Kind = SaveKind.Installation });
                }
                if (lmb || name != null || _found.Count > before) _runnerRoots.Add(root);
                if (!isNew) return;

                // Copies kept by the runner's own launcher (VIctory Suspect): launcher\saves\<play>\saves. The five newest.
                var copies = new[] { Path.Combine(root, "launcher", "saves"), Path.Combine(root, "launcher", "save-backups") }
                    .SelectMany(SafeDirs)
                    .Where(c => Directory.Exists(Path.Combine(c, "saves")) && HasContainers(Path.Combine(c, "saves"), 3))
                    .OrderByDescending(Directory.GetLastWriteTime).Take(5);
                foreach (var copy in copies)
                {
                    var note = ReadNote(Path.Combine(copy, "name.txt"))
                               ?? (string.Equals(Path.GetFileName(Path.GetDirectoryName(copy)), "save-backups", StringComparison.OrdinalIgnoreCase) ? "backup" : "copie");
                    Add(Path.Combine(copy, "saves"), label + " · « " + note + " »", SaveKind.Snapshot);
                    _runnerRoots.Add(root);
                }
            }

            /// <summary>A TITLE_ID folder: its live saves, and the backup copies some runners keep beside it (saves-backup-*).</summary>
            private void Title(string title, string label)
            {
                Saves(Path.Combine(title, "saves"), label);
                var copies = SafeDirs(title)
                    .Where(d => !string.Equals(Path.GetFileName(d), "saves", StringComparison.OrdinalIgnoreCase)
                                && Path.GetFileName(d).StartsWith("saves", StringComparison.OrdinalIgnoreCase))
                    .Select(d => Directory.Exists(Path.Combine(d, "saves")) ? Path.Combine(d, "saves") : d)
                    .Where(d => HasContainers(d, 3))
                    .OrderByDescending(Directory.GetLastWriteTime).Take(5);
                foreach (var copy in copies) Saves(copy, label);
            }

            /// <summary>
            /// One saves folder. data\TITLE_ID\saves is a runner's live folder (it can receive a save). Any other folder
            /// holding the game's containers is a copy (a backup made by a runner): it can only be a source.
            /// </summary>
            public void Saves(string saves, string name)
            {
                if (!Directory.Exists(saves) || IsExcluded(saves)) return;
                var title = Directory.GetParent(saves);
                var data = title?.Parent;
                var live = string.Equals(Path.GetFileName(saves), "saves", StringComparison.OrdinalIgnoreCase)
                           && title != null && data != null && IsTitleId(title.Name)
                           && string.Equals(data.Name, "data", StringComparison.OrdinalIgnoreCase);
                if (!live && !HasContainers(saves, 3)) return;

                if (name == null)
                {
                    // Up to the runner folder: ...\<runner>\data\TITLE_ID\saves, or the folder above a copy.
                    var dir = live ? data.Parent : Directory.GetParent(saves);
                    while (dir != null && !live && (IsTitleId(dir.Name) || dir.Name.StartsWith("saves", StringComparison.OrdinalIgnoreCase)
                                                    || string.Equals(dir.Name, "data", StringComparison.OrdinalIgnoreCase)))
                        dir = dir.Parent;
                    name = dir != null ? NameOf(dir.FullName) : saves;
                }
                if (live) Add(saves, name, SaveKind.Runner);
                else Add(saves, name + " · copie", SaveKind.Snapshot);
            }

            public void ProgramFolder(string exe)
            {
                try
                {
                    var dir = Path.GetDirectoryName(exe);
                    if (string.Equals(Path.GetFileNameWithoutExtension(exe), "AmericasLauncher", StringComparison.OrdinalIgnoreCase))
                    {
                        // A portable AmericasLauncher keeps its data next to it.
                        AmericasLauncher(Path.Combine(dir, "LauncherData", "AmericasLauncher"));
                        Root(Path.Combine(dir, "LauncherData"), null);
                        foreach (var sub in SafeDirs(Path.Combine(dir, "LauncherData"))) Root(sub, null);
                        return;
                    }
                    // The runner folder can be the exe's folder or one or two levels above (bin\larp.exe).
                    for (var i = 0; i < 3 && dir != null; i++, dir = Path.GetDirectoryName(dir)) Root(dir, null);
                }
                catch (Exception ex) when (ex is ArgumentException || ex is PathTooLongException) { }
            }

            /// <summary>AmericasLauncher's folders from its config.json, its local saves and its backups.</summary>
            public void AmericasLauncher(string alRoot)
            {
                if (!Directory.Exists(alRoot) || !_alRoots.Add(SaveService.Normalize(alRoot))) return;
                var dataHome = Path.GetDirectoryName(SaveService.Normalize(alRoot));
                foreach (var known in KnownFolders) Root(Path.Combine(dataHome, known.Key), known.Value);

                foreach (var path in PathsIn(Path.Combine(alRoot, "config.json")))
                {
                    Root(path, null, mayBeData: true);
                    if (File.Exists(path) && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) ProgramFolder(path);
                }

                // Saves exported or imported in AmericasLauncher: saves\saves.<name>.zip
                foreach (var zip in SafeFiles(Path.Combine(alRoot, "saves"), "saves.*.zip"))
                {
                    var stem = Path.GetFileNameWithoutExtension(zip);
                    Add(zip, "AmericasLauncher · " + stem.Substring("saves.".Length), SaveKind.Zip);
                }
                // Its automatic backups: the five newest.
                var backups = Directory.Exists(Path.Combine(alRoot, "save-backups"))
                    ? SafeFilesDeep(Path.Combine(alRoot, "save-backups"), "*.zip").OrderByDescending(File.GetLastWriteTime).Take(5)
                    : Enumerable.Empty<string>();
                foreach (var zip in backups)
                    Add(zip, "Backup AmericasLauncher · " + File.GetLastWriteTime(zip).ToString("dd/MM HH:mm"), SaveKind.Zip);
            }

            /// <summary>Folder paths written in the small settings files of each runner folder found so far.</summary>
            public void FollowSettingsFiles()
            {
                foreach (var root in _runnerRoots.ToList())
                {
                    var files = new List<string>();
                    foreach (var pattern in new[] { "*.txt", "*.toml", "*.json", "*.ini", "*.cfg" })
                    {
                        files.AddRange(SafeFiles(root, pattern));
                        files.AddRange(SafeFiles(Path.Combine(root, "launcher"), pattern));
                    }
                    foreach (var file in files)
                        foreach (var path in PathsIn(file))
                            Root(path, null, mayBeData: true);
                }
            }

            private void Add(string path, string name, SaveKind kind)
            {
                var full = SaveService.Normalize(path);
                if (!_paths.Add(full)) return;
                var loc = SaveService.Describe(full, name, kind);
                // A copy is named after the moment it holds: "VIctory Suspect · « After playing » du 27/12 00:37".
                var when = loc.Summary.SavedAt ?? loc.Summary.LastWrite;
                if (kind == SaveKind.Snapshot && when.HasValue) loc.Name += " du " + when.Value.ToString("dd/MM HH:mm");
                _found.Add(loc);
            }

            public List<SaveLocation> Result()
            {
                // At most five copies per runner, the newest: older ones stay reachable with Parcourir.
                var tooOld = _found.Where(s => s.Kind == SaveKind.Snapshot)
                    .GroupBy(s => s.Name.Split(new[] { " · " }, StringSplitOptions.None)[0], StringComparer.OrdinalIgnoreCase)
                    .SelectMany(g => g.OrderByDescending(s => s.Summary.SavedAt ?? s.Summary.LastWrite).Skip(5)).ToList();
                foreach (var s in tooOld) _found.Remove(s);

                // Same name twice (two copies of Vodka): add where each one is.
                foreach (var group in _found.GroupBy(s => s.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
                    foreach (var s in group) s.Name += "  (" + ShortPlace(s.Path) + ")";

                var withSlots = _found.Where(s => s.HasSlots).ToList();
                var newest = withSlots.OrderByDescending(s => s.Summary.SavedAt).FirstOrDefault();
                var best = withSlots.OrderByDescending(s => s.Summary.Progress).ThenByDescending(s => s.Summary.SavedAt).FirstOrDefault();
                foreach (var s in _found)
                {
                    var tags = new List<string>();
                    if (s == newest) tags.Add("LA PLUS RÉCENTE");
                    if (s == best && withSlots.Count > 1) tags.Add("LA PLUS AVANCÉE");
                    if (s.IsShared) tags.Add("PARTAGÉES");
                    else if (s.Kind == SaveKind.Zip) tags.Add("ZIP");
                    else if (s.Kind == SaveKind.Snapshot) tags.Add("COPIE");
                    else if (s.Summary.Files == 0) tags.Add("VIDE");
                    s.Tag = string.Join("  ·  ", tags);
                }

                return _found
                    .OrderBy(s => s.Kind)
                    .ThenByDescending(s => s.HasSlots)
                    .ThenByDescending(s => s.Summary.SavedAt ?? s.Summary.LastWrite ?? DateTime.MinValue)
                    .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
        }

        // ---------- Names ----------

        private static readonly HashSet<string> GenericFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "data", "bin", "release", "build", "x64", "publish", "files", "game" };

        private static string NameOf(string root)
        {
            if (IsLmb(root)) return "LMB · " + Path.GetFileName(root);
            root = root.TrimEnd('\\');
            // ...\myrunner\data\data: name it after "myrunner", not "data".
            var up = root;
            while (GenericFolders.Contains(Path.GetFileName(up)) && Path.GetDirectoryName(up) != null && Path.GetDirectoryName(up).Length > 3)
                up = Path.GetDirectoryName(up);
            var folder = Path.GetFileName(up);
            if (KnownFolders.TryGetValue(folder, out var known)) return known;
            // A versioned folder of a known runner: "LarpMoreBetter-0.9.0", "vodka-1.4".
            if (folder.StartsWith("LarpMoreBetter", StringComparison.OrdinalIgnoreCase)) return "LMB (" + folder + ")";
            foreach (var k in KnownFolders.OrderByDescending(pair => pair.Key.Length))
                if (folder.Length > k.Key.Length + 1 && folder.StartsWith(k.Key, StringComparison.OrdinalIgnoreCase)
                    && "-_ .".IndexOf(folder[k.Key.Length]) >= 0)
                    return k.Value + " (" + folder + ")";
            foreach (var dir in new[] { root, Path.Combine(root, "bin"), up, Path.Combine(up, "bin") })
                foreach (var exe in RunnerExes)
                    if (File.Exists(Path.Combine(dir, exe[0]))) return exe[1] + " (" + folder + ")";
            return folder;
        }

        private static string ShortPlace(string path)
        {
            var parts = path.Split('\\');
            return parts.Length > 4 ? parts[0] + "\\…\\" + string.Join("\\", parts.Skip(parts.Length - 5).Take(2)) : path;
        }

        private static string ReadNote(string file)
        {
            try
            {
                if (!File.Exists(file) || new FileInfo(file).Length > 400) return null;
                var text = File.ReadAllText(file).Trim();
                return text.Length > 0 ? text : null;
            }
            catch (Exception) { return null; }
        }

        // ---------- Sources outside the folders ----------

        private static IEnumerable<string> RunningPrograms()
        {
            var list = new List<string>();
            foreach (var name in ProgramNames)
            {
                Process[] procs;
                try { procs = Process.GetProcessesByName(name); }
                catch (Exception) { continue; }
                foreach (var p in procs)
                {
                    try { list.Add(p.MainModule.FileName); }
                    catch (Exception) { /* another user's process, or access denied */ }
                    finally { p.Dispose(); }
                }
            }
            return list;
        }

        private static IEnumerable<string> ShortcutTargets()
        {
            var targets = new List<string>();
            var places = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
            };
            object shell = null;
            try
            {
                var type = Type.GetTypeFromProgID("WScript.Shell");
                if (type == null) return targets;
                shell = Activator.CreateInstance(type);
                foreach (var place in places.Where(Directory.Exists))
                    foreach (var lnk in SafeFilesDeep(place, "*.lnk").Take(800))
                    {
                        try
                        {
                            var shortcut = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                            var target = shortcut.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, shortcut, null) as string;
                            if (string.IsNullOrEmpty(target)) continue;
                            var exe = Path.GetFileNameWithoutExtension(target);
                            if (ProgramNames.Any(n => string.Equals(n, exe, StringComparison.OrdinalIgnoreCase))) targets.Add(target);
                        }
                        catch (Exception) { }
                    }
            }
            catch (Exception) { }
            finally
            {
                if (shell != null && System.Runtime.InteropServices.Marshal.IsComObject(shell))
                    System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);
            }
            return targets;
        }

        /// <summary>Existing folder or file paths written in a small text file (JSON escapes included).</summary>
        private static IEnumerable<string> PathsIn(string file)
        {
            var result = new List<string>();
            try
            {
                if (!File.Exists(file) || new FileInfo(file).Length > 512 * 1024) return result;
                var text = File.ReadAllText(file).Replace("\\\\", "\\").Replace("/", "\\");
                foreach (Match m in Regex.Matches(text, @"[A-Za-z]:\\[^""'<>|\r\n\t*?]+"))
                {
                    var path = m.Value.Trim().TrimEnd('\\', ',', ';', ' ');
                    try
                    {
                        if (Directory.Exists(path) || File.Exists(path)) result.Add(path);
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
            return result.Distinct(StringComparer.OrdinalIgnoreCase);
        }

        // ---------- Safe file system helpers ----------

        private static IEnumerable<string> SafeDirs(string dir)
        {
            try { return Directory.Exists(dir) ? Directory.GetDirectories(dir) : new string[0]; }
            catch (Exception) { return new string[0]; }
        }

        private static IEnumerable<string> SafeFiles(string dir, string pattern)
        {
            try { return Directory.Exists(dir) ? Directory.GetFiles(dir, pattern) : new string[0]; }
            catch (Exception) { return new string[0]; }
        }

        private static IEnumerable<string> SafeFilesDeep(string dir, string pattern)
        {
            var list = new List<string>(SafeFiles(dir, pattern));
            foreach (var sub in SafeDirs(dir))
                if (!IsReparse(sub)) list.AddRange(SafeFilesDeep(sub, pattern));
            return list;
        }

        private static bool IsReparse(string dir)
        {
            try { return (File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0; }
            catch (Exception) { return true; }
        }
    }
}
