using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SaveTransfer
{
    /// <summary>A save shared by the community: one click (AmericasLauncher's GitHub) or a page to open (LibertyCity).</summary>
    public sealed class CommunitySave
    {
        public string Title { get; set; }
        public string Detail { get; set; }
        public string Source { get; set; }
        public bool IsDirect { get; set; }       // true: downloaded and installed here; false: opens the page in the browser
        public string Url { get; set; }
        public string FileName { get; set; }     // for a direct save: the zip name in AmericasLauncher's saves folder
        public int Order { get; set; }

        public string Pill => IsDirect ? "1 CLIC" : "LIEN";
        public string Line2 => Detail + "  ·  " + Source;
    }

    public static class CommunityService
    {
        private const string Base = "https://raw.githubusercontent.com/isaac-btw/AmericasLauncher/main/saves/";
        private const long MaxZipBytes = 100L * 1024 * 1024;
        public static string CacheDir => Path.Combine(SaveService.AppHome, "community");

        // The AmericasLauncher saves, read once to name them well and sort them by the story. The progress and the last
        // mission are what the zips held when they were checked; the real values are read again after the download.
        private static readonly object[][] Known =
        {
            new object[] { "Chapter 1 - Jason House",                   10, "Chapitre 1 · Juste après le prologue",       "1,6 %  ·  début du chapitre 1" },
            new object[] { "%20 Story",                                 11, "Chapitre 1 · « Bye bye Don »",               "12,7 %" },
            new object[] { "Chapter 1 - Missions 1-19",                 12, "Chapitre 1 · Missions 1 à 19",               "15 %  ·  « Recalibration »" },
            new object[] { "Chapter 2 - Can control both characters",   20, "Chapitre 2 · Les deux persos jouables",      "20,6 %  ·  « Coffee Break »" },
            new object[] { "Chapter 2 - Missions 1-10",                 21, "Chapitre 2 · Missions 1 à 10",               "27,6 %  ·  « Afternoon Delight »" },
            new object[] { "Chapter 3 - Start",                         30, "Chapitre 3 · Début",                         "22,2 %  ·  « Welcome to Vice City »" },
            new object[] { "Chapter 3 - Missions 1-5",                  31, "Chapitre 3 · Missions 1 à 5",                "33,9 %  ·  « Mami Knows Best »" },
            new object[] { "%50 Story",                                 32, "Histoire · « Dubious Provenance »",          "37,9 %" },
            new object[] { "%70 Story",                                 40, "Histoire · « Company Cars »",                "55,2 %" },
            new object[] { "%100 Story",                                90, "Histoire terminée à 100 %",                  "100 %  ·  « The End of the Road »" },
            new object[] { "Modded Starter - Maxed Everything!!!!",     95, "Départ moddé · Tout au max",                 "1,6 %  ·  save modifiée" },
        };

        // LibertyCity forbids automated downloads: these only open the page, the player downloads and drops the zip here.
        private static readonly CommunitySave[] Links =
        {
            Link(1,  "Après le prologue",                          "Prologue terminé  ·  Xbox 1.0.2.1, VIctory", "YourDevil54", "https://libertycity.net/files/gta-6/249437-savegame-prologue-completed-1-0-2-1.html"),
            Link(22, "Chapitre 2 · Avant le casse du strip club",  "37 %  ·  Xbox, Vodka, LARP",                 "STR1KE",      "https://libertycity.net/files/gta-6/249873-37-save-game-with-46000-xbox-vodka-larp.html"),
            Link(33, "Chapitre 3 · Après « Full House »",          "Chapitre 3  ·  VIctory",                     "WEBCHIK",     "https://libertycity.net/files/gta-6/248575-after-the-full-house-mission-chapter-3.html"),
            Link(34, "Chapitre 3 · Avant le casse de la banque",   "65 %  ·  Xbox, Vodka, LARP",                 "Str1ke",      "https://libertycity.net/files/gta-6/250553-65-game-completion-200000-xbox-vodka.html"),
            Link(50, "Chapitre 4 · Fin du chapitre",               "92 %  ·  Xbox, Vodka, LARP",                 "Str1ke",      "https://libertycity.net/files/gta-6/251436-92-game-completion-save-with-185000.html"),
            Link(60, "Juste avant la mission finale",              "99 %  ·  Xbox, Vodka, LARP",                 "STR1KE",      "https://libertycity.net/files/gta-6/251430-99-completed-save-85005-xbox-vodka-larp.html"),
            Link(91, "100 % · Après « End of the Road »",          "100 %  ·  VIctory",                          "Alex 981",    "https://libertycity.net/files/gta-6/249343-100-completion-save-after-the-end-of.html"),
        };

        private static CommunitySave Link(int order, string title, string detail, string author, string url) => new CommunitySave
        {
            Order = order, Title = title, Detail = detail, Source = "LibertyCity, par " + author, IsDirect = false, Url = url,
        };

        static CommunityService()
        {
            // .NET Framework 4.8 may default to old TLS versions; GitHub needs TLS 1.2.
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        }

        /// <summary>The list: AmericasLauncher's current index (new saves included) and the LibertyCity pages.</summary>
        public static List<CommunitySave> Catalog()
        {
            var names = new List<string>();
            try
            {
                var json = Download(Base + "index.json", 64 * 1024);
                names.AddRange(Regex.Matches(Encoding.UTF8.GetString(json), "\"((?:[^\"\\\\]|\\\\.)*)\"").Cast<Match>()
                    .Select(m => Regex.Unescape(m.Groups[1].Value))
                    .Where(n => n.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)));
            }
            catch (Exception)
            {
                // Offline: the saves already downloaded and the known ones are still listed.
                names.AddRange(Known.Select(k => (string)k[0] + ".zip"));
            }

            var list = new List<CommunitySave>();
            foreach (var file in names.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var stem = Path.GetFileNameWithoutExtension(file);
                var known = Known.FirstOrDefault(k => string.Equals((string)k[0], stem, StringComparison.OrdinalIgnoreCase));
                list.Add(new CommunitySave
                {
                    FileName = file,
                    Url = Base + Uri.EscapeDataString(file),
                    IsDirect = true,
                    Order = known != null ? (int)known[1] : 80,
                    Title = known != null ? (string)known[2] : "Nouveau · " + stem,
                    Detail = known != null ? (string)known[3] : "ajoutée récemment",
                    Source = "AmericasLauncher",
                });
            }
            list.AddRange(Links);
            return list.OrderBy(s => s.Order).ToList();
        }

        /// <summary>Downloads a direct save (or takes it from the cache) and returns it as a zip save, checked.</summary>
        public static SaveLocation Fetch(CommunitySave save, Action<string> status, CancellationToken cancel)
        {
            if (!save.IsDirect) throw new InvalidOperationException("Cette save s'installe depuis sa page.");
            Directory.CreateDirectory(CacheDir);
            var safe = new string(save.FileName.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray());
            var zip = Path.Combine(CacheDir, safe);

            var fresh = File.Exists(zip) && File.GetLastWriteTime(zip) > DateTime.Now.AddDays(-7);
            if (!fresh)
            {
                status("Téléchargement de « " + save.Title + " »…");
                var temp = zip + ".download";
                try
                {
                    DownloadTo(save.Url, temp, MaxZipBytes, cancel, (done, total) =>
                        status("Téléchargement de « " + save.Title + " »… " + (total > 0 ? (done * 100 / total) + " %" : (done / 1024) + " Ko")));
                    if (File.Exists(zip)) File.Delete(zip);
                    File.Move(temp, zip);
                }
                finally
                {
                    if (File.Exists(temp)) File.Delete(temp);
                }
            }

            status("Vérification de la save…");
            var loc = SaveService.Describe(zip, save.Title, SaveKind.Zip);
            if (loc.Summary.HasProgramFiles)
            {
                File.Delete(zip);
                throw new InvalidDataException("Ce zip contient un programme : il a été refusé et supprimé.");
            }
            if (!loc.Summary.HasGameFiles)
            {
                File.Delete(zip);
                throw new InvalidDataException("Ce zip ne contient pas de save du jeu.");
            }
            return loc;
        }

        private static byte[] Download(string url, long max)
        {
            using (var ms = new MemoryStream())
            {
                var request = Request(url);
                using (var response = request.GetResponse())
                using (var stream = response.GetResponseStream())
                {
                    var buffer = new byte[16384];
                    int n;
                    while ((n = stream.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        ms.Write(buffer, 0, n);
                        if (ms.Length > max) throw new IOException("Réponse trop grande.");
                    }
                }
                return ms.ToArray();
            }
        }

        private static void DownloadTo(string url, string path, long max, CancellationToken cancel, Action<long, long> progress)
        {
            var request = Request(url);
            using (cancel.Register(request.Abort))
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var stream = response.GetResponseStream())
            using (var file = File.Create(path))
            {
                var total = response.ContentLength;
                if (total > max) throw new IOException("Le fichier est trop gros (" + total / (1024 * 1024) + " Mo).");
                var buffer = new byte[65536];
                long done = 0, lastReport = 0;
                int n;
                while ((n = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    cancel.ThrowIfCancellationRequested();
                    file.Write(buffer, 0, n);
                    done += n;
                    if (done > max) throw new IOException("Le fichier est trop gros.");
                    if (done - lastReport > 256 * 1024) { progress(done, total); lastReport = done; }
                }
                progress(done, total);
            }
        }

        private static HttpWebRequest Request(string url)
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "SaveTransfer/1.2";
            request.Timeout = 20000;
            request.ReadWriteTimeout = 30000;
            return request;
        }
    }
}
