using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace BureautiqueApp.PcTools;

/// <summary>Une catégorie du mode Big Picture.</summary>
public static class BpCategory
{
    public const string Games = "Jeux";
    public const string Launchers = "Launchers";
    public const string Office = "Bureautique";
    public const string Create = "Création";
    public const string Media = "Médias & web";
    public const string Other = "Autres";

    public static readonly string[] All = { Games, Launchers, Office, Create, Media, Other };
}

/// <summary>Un élément lançable : jeu, launcher ou appli.</summary>
public sealed class BpItem
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Category { get; set; } = BpCategory.Other;
    public string Source { get; init; } = "";        // Steam, Epic, Riot, Menu Démarrer, Perso
    public string Launch { get; init; } = "";        // chemin (.lnk, .exe…) ou lien (steam://…)
    public string Args { get; init; } = "";
    public string? IconPath { get; init; }           // fichier dont on prend l'icône
    public string? Cover { get; init; }              // jaquette (Steam)
    public string? Folder { get; init; }             // dossier à ouvrir (« Ouvrir l'emplacement »)
    public GameEntry? Game { get; init; }            // jeu détecté (lancé par sa plateforme)
    public bool IsNew { get; set; }

    public bool CanRunAsAdmin => Game == null && (Launch.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || Launch.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase));
}

/// <summary>Élément ajouté à la main dans le mode Big Picture.</summary>
public sealed class BpCustomItem
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public string Args { get; set; } = "";
    public string Category { get; set; } = BpCategory.Other;
}

/// <summary>Réglages et listes du mode Big Picture (enregistrés avec la config).</summary>
public sealed class BigPictureSettings
{
    public bool OpenAtStartup { get; set; }
    public bool ReturnAfterGame { get; set; } = true;
    public bool Sounds { get; set; } = true;
    public List<BpCustomItem> Custom { get; set; } = new();
    public Dictionary<string, string> Categories { get; set; } = new();   // catégorie choisie à la main (id → catégorie)
    public List<string> Hidden { get; set; } = new();
    public List<string> Favorites { get; set; } = new();
    public List<string> Recent { get; set; } = new();                    // du plus récent au plus ancien
    public List<string> Known { get; set; } = new();                     // déjà vus (pour repérer les nouveaux)
    public Dictionary<string, string> Images { get; set; } = new();       // image choisie à la main (id → fichier copié)
}

/// <summary>
/// Trouve tout ce qui se lance sur le PC : jeux (Steam, Epic, Riot), launchers et applis (raccourcis du menu Démarrer),
/// les range par catégorie et surveille les nouvelles installations.
/// </summary>
public static class AppCatalog
{
    // ----- Classement par nom (mots entiers, insensible à la casse) -----

    private static readonly (string Category, Regex Pattern)[] Rules =
    {
        (BpCategory.Launchers, Words("steam", "epic games launcher", "rockstar games launcher", "ubisoft connect", "uplay", "ea app", "ea desktop",
            "origin", "battle\\.net", "gog galaxy", "riot client", "xbox", "amazon games", "itch", "heroic games launcher", "playnite",
            "curseforge", "minecraft launcher", "prism launcher", "legacy games", "bethesda\\.net launcher", "wargaming\\.net game center",
            "game center", "launcher")),
        (BpCategory.Office, Words("word", "excel", "powerpoint", "outlook", "onenote", "access", "publisher", "teams", "microsoft 365",
            "office", "libreoffice", "openoffice", "onlyoffice", "wps office", "writer", "calc", "impress", "notion", "obsidian",
            "acrobat", "adobe reader", "foxit", "sumatrapdf", "pdf", "evernote", "thunderbird", "zoom", "slack", "todoist", "joplin",
            "anki", "trello", "clickup", "calendrier", "calendar")),
        (BpCategory.Create, Words("visual studio", "visual studio code", "vs code", "godot", "unity", "unity hub", "unreal", "epic games launcher dev",
            "blender", "photoshop", "illustrator", "premiere", "after effects", "lightroom", "indesign", "gimp", "krita", "inkscape",
            "figma", "davinci resolve", "obs studio", "obs", "audacity", "fl studio", "ableton", "reaper", "aseprite", "git",
            "github desktop", "android studio", "rider", "intellij", "pycharm", "webstorm", "notepad\\+\\+", "paint\\.net",
            "substance", "maya", "3ds max", "zbrush", "clip studio", "affinity", "capcut", "shotcut", "kdenlive", "handbrake",
            "lm studio", "comfyui", "magicavoxel", "tiled", "fmod", "wwise")),
        (BpCategory.Media, Words("spotify", "vlc", "discord", "deezer", "netflix", "prime video", "disney\\+", "mpc-hc", "mpc-be",
            "foobar2000", "itunes", "apple music", "plex", "kodi", "twitch", "whatsapp", "telegram", "messenger", "signal",
            "google chrome", "chrome", "firefox", "microsoft edge", "opera", "opera gx", "brave", "vivaldi", "tor browser",
            "teamspeak", "mumble", "guilded", "potplayer", "musicbee", "qbittorrent", "youtube music", "steam link")),
    };

    private static Regex Words(params string[] words) =>
        new(@"(?<![\p{L}\d])(" + string.Join("|", words) + @")(?![\p{L}\d])", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Ce qui n'est pas une appli à lancer (désinstalleurs, aides, sites web…).</summary>
    private static readonly Regex Junk = new(
        @"(?<![\p{L}])(uninstall|uninstaller|désinstaller|desinstaller|remove|readme|lisez-?moi|help|aide|manual|manuel|documentation|docs|" +
        @"website|site web|web site|support|license|licence|release notes|changelog|what's new|crash|report|bug|safe mode|mode sans échec|" +
        @"updater|update|repair|réparer|setup|install|installer|configuration tool|reset|feedback)(?![\p{L}])",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Exe qui ne sont que des installeurs / désinstalleurs (« Update.exe » reste permis : Discord et GitHub Desktop passent par lui).</summary>
    private static readonly Regex JunkExe = new(@"^(unins\d*|uninstall\w*|uninst|setup|installer|install|vcredist\w*|dxsetup|crashreporter\w*)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Dossiers où sont installés les jeux (un raccourci qui pointe là = un jeu).</summary>
    private static readonly string[] GameFolders =
    {
        @"\steamapps\common\", @"\epic games\", @"\rockstar games\", @"\riot games\", @"\ubisoft game launcher\games\",
        @"\ea games\", @"\gog galaxy\games\", @"\gog games\", @"\xboxgames\", @"\games\", @"\jeux\", @"\battle.net\",
        @"\blizzard\", @"\amazon games\library\", @"\itch\apps\", @"\origin games\",
    };

    /// <summary>Launchers dont l'exe se trouve dans un dossier de jeux (ils ne doivent pas passer pour des jeux).</summary>
    private static readonly Regex LauncherExe = new(
        @"^(epicgameslauncher|launcher|rockstarservice|riotclientservices|upc|uplay|eadesktop|origin|battle\.net( launcher)?|galaxyclient|steam)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Catégorie devinée à partir du nom et de la cible.</summary>
    public static string Guess(string name, string target)
    {
        string lower = target.Replace('/', '\\').ToLowerInvariant();
        string exe = Path.GetFileNameWithoutExtension(lower);
        bool launcherExe = LauncherExe.IsMatch(exe);
        if (!launcherExe && GameFolders.Any(lower.Contains) && !Rules[0].Pattern.IsMatch(name)) return BpCategory.Games;
        foreach (var (category, pattern) in Rules)
            if (pattern.IsMatch(name) || pattern.IsMatch(exe)) return category;
        return BpCategory.Other;
    }

    public static bool IsJunk(string name) => Junk.IsMatch(name);

    // ----- Scan complet -----

    /// <summary>Tout ce qui se lance, déjà rangé (les choix faits à la main passent devant).</summary>
    public static List<BpItem> Scan(BigPictureSettings settings, IEnumerable<CustomGame> customGames)
    {
        var items = new List<BpItem>();
        var games = GameLibrary.Scan(customGames);
        foreach (var g in games)
        {
            items.Add(new BpItem
            {
                Id = g.Id, Name = g.Name, Category = BpCategory.Games, Source = g.Source, Launch = g.Launch, Args = g.LaunchArgs ?? "",
                Cover = g.Cover, IconPath = g.IconPath ?? (g.Source == "Perso" ? g.Launch : null), Game = g,
                Folder = g.IconPath != null ? Path.GetDirectoryName(g.IconPath) : null,
            });
        }

        // Les jeux de plateformes ont souvent aussi un raccourci dans le menu Démarrer : on ne les montre qu'une fois.
        var gameNames = new HashSet<string>(games.Select(g => Normalize(g.Name)));
        foreach (var lnk in StartMenuShortcuts())
        {
            if (gameNames.Contains(Normalize(lnk.Name))) continue;
            items.Add(lnk);
        }

        foreach (var c in settings.Custom)
        {
            items.Add(new BpItem
            {
                Id = "custom:" + c.Path.ToLowerInvariant(), Name = c.Name, Category = c.Category, Source = "Perso",
                Launch = c.Path, Args = c.Args, IconPath = c.Path, Folder = SafeDirectory(c.Path),
            });
        }

        // Doublons (même nom dans la même catégorie : ex. un raccourci dans « Tous les utilisateurs » et dans le profil).
        var result = items
            .GroupBy(i => i.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
            .GroupBy(i => (Normalize(i.Name), i.Game != null)).Select(g => g.First())
            .ToList();

        foreach (var item in result)
        {
            if (settings.Categories.TryGetValue(item.Id, out var chosen) && BpCategory.All.Contains(chosen)) item.Category = chosen;
        }
        return result.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static string Normalize(string name) =>
        Regex.Replace(name.ToLowerInvariant(), @"[^\p{L}\d]+", "");

    private static string? SafeDirectory(string path)
    {
        try { return Path.GetDirectoryName(path); } catch { return null; }
    }

    // ----- Menu Démarrer -----

    public static string[] StartMenuFolders => new[]
    {
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs"),
    };

    /// <summary>Sous-dossiers du menu Démarrer qui ne contiennent que des outils de Windows.</summary>
    private static readonly string[] SkippedFolders =
    {
        @"\windows tools\", @"\outils windows\", @"\administrative tools\", @"\outils d'administration windows\", @"\accessibility\",
        @"\accessibilité\", @"\startup\", @"\démarrage\", @"\windows powershell\", @"\system tools\", @"\outils système\",
        @"\windows accessories\", @"\accessoires windows\", @"\maintenance\",
    };

    private static IEnumerable<BpItem> StartMenuShortcuts()
    {
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows).ToLowerInvariant() + "\\";
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 4 };
        foreach (var root in StartMenuFolders)
        {
            if (!Directory.Exists(root)) continue;
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(root, "*.lnk", options).ToList(); } catch { continue; }
            foreach (var file in files)
            {
                string lowerFile = file.ToLowerInvariant();
                if (SkippedFolders.Any(lowerFile.Contains)) continue;
                string name = Path.GetFileNameWithoutExtension(file);
                if (IsJunk(name)) continue;

                var link = ShellLinks.Read(file);
                if (link == null) continue;
                string target = link.Value.Target;
                // Raccourcis « avancés » (Office, certaines applis) : pas de chemin lisible, mais ils se lancent quand même.
                if (target.Length > 0)
                {
                    string ext = Path.GetExtension(target).ToLowerInvariant();
                    if (ext != ".exe") continue;                                   // documents, pages web, .chm…
                    if (target.ToLowerInvariant().StartsWith(windows)) continue;   // outils de Windows (cmd, regedit…)
                    if (JunkExe.IsMatch(Path.GetFileNameWithoutExtension(target))) continue;
                    if (!File.Exists(target)) continue;                            // raccourci cassé (appli désinstallée)
                }

                yield return new BpItem
                {
                    Id = "lnk:" + lowerFile, Name = name, Category = Guess(name, target), Source = "Menu Démarrer",
                    // L'icône vient du raccourci lui-même : c'est la bonne même quand la cible est un lanceur générique (Update.exe…).
                    Launch = file, IconPath = file, Folder = target.Length > 0 ? Path.GetDirectoryName(target) : Path.GetDirectoryName(file),
                };
            }
        }
    }

    // ----- Lancement -----

    public static void Start(BpItem item, bool asAdmin = false)
    {
        if (item.Game != null && !asAdmin) { GameLibrary.Start(item.Game); return; }
        var psi = new ProcessStartInfo(item.Launch, item.Args) { UseShellExecute = true };
        if (File.Exists(item.Launch) && !item.Launch.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            psi.WorkingDirectory = Path.GetDirectoryName(item.Launch) ?? "";
        if (asAdmin) psi.Verb = "runas";
        Process.Start(psi)?.Dispose();
    }

    // ----- Surveillance des installations -----

    /// <summary>
    /// Prévient (avec un délai, le temps que l'installation se termine) quand le menu Démarrer ou une bibliothèque de jeux change.
    /// </summary>
    public sealed class Watcher : IDisposable
    {
        private readonly List<FileSystemWatcher> _watchers = new();
        private readonly Timer _debounce;
        public event Action? Changed;

        public Watcher()
        {
            _debounce = new Timer(_ => Changed?.Invoke(), null, Timeout.Infinite, Timeout.Infinite);
            foreach (var folder in StartMenuFolders) Watch(folder, "*.lnk", true);
            foreach (var folder in GameLibrary.WatchFolders())
                Watch(folder, folder.EndsWith("Manifests", StringComparison.OrdinalIgnoreCase) ? "*.item" : "appmanifest_*.acf", false);
        }

        private void Watch(string folder, string filter, bool subfolders)
        {
            if (!Directory.Exists(folder)) return;
            try
            {
                var w = new FileSystemWatcher(folder, filter) { IncludeSubdirectories = subfolders, NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite };
                FileSystemEventHandler poke = (_, _) => _debounce.Change(4000, Timeout.Infinite);
                w.Created += poke;
                w.Deleted += poke;
                w.Changed += poke;
                w.Renamed += (_, _) => _debounce.Change(4000, Timeout.Infinite);
                w.EnableRaisingEvents = true;
                _watchers.Add(w);
            }
            catch { }
        }

        public void Dispose()
        {
            foreach (var w in _watchers) w.Dispose();
            _watchers.Clear();
            _debounce.Dispose();
        }
    }
}

/// <summary>Lecture des raccourcis Windows (.lnk) avec l'API du Shell.</summary>
internal static class ShellLinks
{
    public static (string Target, string Args)? Read(string lnk)
    {
        object? obj = null;
        try
        {
            obj = new CShellLink();
            ((IPersistFile)obj).Load(lnk, 0);
            var link = (IShellLinkW)obj;
            var path = new StringBuilder(1024);
            link.GetPath(path, path.Capacity, IntPtr.Zero, 0);
            var args = new StringBuilder(1024);
            link.GetArguments(args, args.Capacity);
            return (Environment.ExpandEnvironmentVariables(path.ToString()), args.ToString());
        }
        catch { return null; }
        finally
        {
            if (obj != null && Marshal.IsComObject(obj)) Marshal.ReleaseComObject(obj);
        }
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class CShellLink { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, IntPtr findData, uint flags);
        void GetIDList(out IntPtr idList);
        void SetIDList(IntPtr idList);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int max);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int max);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int max);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
    }
}
