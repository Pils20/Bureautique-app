using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace BureautiqueApp.PcTools;

/// <summary>Un jeu installé (Steam, Epic, Riot ou ajouté à la main).</summary>
public sealed class GameEntry
{
    public string Id { get; init; } = "";          // « steam:730 », « epic:Fortnite », « riot:valorant », « custom:… »
    public string Name { get; init; } = "";
    public string Source { get; init; } = "";      // Steam | Epic | Riot | Perso
    public string Launch { get; init; } = "";      // lien steam:// / com.epicgames… ou chemin d'exe
    public string? LaunchArgs { get; init; }
    public string? Cover { get; init; }            // image en cache sur ton PC (Steam), sinon null
    public string? ProcessName { get; init; }      // nom du processus du jeu (pour le temps de jeu et les profils)
    public long SteamMinutes { get; init; }        // temps de jeu compté par Steam
    public string? IconPath { get; init; }         // exe du jeu (icône, « ouvrir l'emplacement »), si connu
}

/// <summary>
/// Trouve les jeux installés en lisant les fichiers des launchers (comme le font les « bibliothèques » type Playnite).
/// Les jaquettes viennent du cache d'images que Steam garde déjà sur ton PC.
/// </summary>
public static class GameLibrary
{
    public static List<GameEntry> Scan(IEnumerable<CustomGame> custom)
    {
        var games = new List<GameEntry>();
        try { games.AddRange(Steam()); } catch { }
        try { games.AddRange(Epic()); } catch { }
        try { games.AddRange(Riot()); } catch { }
        foreach (var c in custom)
            games.Add(new GameEntry
            {
                Id = "custom:" + c.Path, Name = c.Name, Source = "Perso", Launch = c.Path,
                ProcessName = Path.GetFileNameWithoutExtension(c.Path), IconPath = c.Path,
            });
        return games.GroupBy(g => g.Id).Select(g => g.First())
                    .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Dossiers à surveiller pour voir arriver un nouveau jeu (manifestes Steam et Epic).</summary>
    public static List<string> WatchFolders()
    {
        var folders = new List<string>();
        try
        {
            string? steam = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")?.GetValue("SteamPath") as string;
            if (steam != null && Directory.Exists(steam))
            {
                steam = steam.Replace('/', '\\');
                folders.Add(Path.Combine(steam, "steamapps"));
                string vdf = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
                if (File.Exists(vdf))
                    foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                        folders.Add(Path.Combine(m.Groups[1].Value.Replace(@"\\", @"\"), "steamapps"));
            }
        }
        catch { }
        folders.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests"));
        return folders.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static void Start(GameEntry game)
    {
        var psi = game.Source == "Perso" || game.Source == "Riot"
            ? new ProcessStartInfo(game.Launch, game.LaunchArgs ?? "") { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(game.Launch) ?? "" }
            : new ProcessStartInfo(game.Launch) { UseShellExecute = true };
        Process.Start(psi)?.Dispose();
    }

    // ----- Steam -----

    private static IEnumerable<GameEntry> Steam()
    {
        string? steam = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")?.GetValue("SteamPath") as string;
        if (steam == null || !Directory.Exists(steam)) yield break;
        steam = steam.Replace('/', '\\');

        var libraries = new List<string> { steam };
        string folders = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
        if (File.Exists(folders))
            foreach (Match m in Regex.Matches(File.ReadAllText(folders), "\"path\"\\s+\"([^\"]+)\""))
                libraries.Add(m.Groups[1].Value.Replace(@"\\", @"\"));

        var playtime = SteamPlaytime(steam);
        foreach (var library in libraries.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string apps = Path.Combine(library, "steamapps");
            if (!Directory.Exists(apps)) continue;
            foreach (var manifest in Directory.GetFiles(apps, "appmanifest_*.acf"))
            {
                string text;
                try { text = File.ReadAllText(manifest); } catch { continue; }
                string id = Regex.Match(text, "\"appid\"\\s+\"(\\d+)\"").Groups[1].Value;
                string name = Regex.Match(text, "\"name\"\\s+\"([^\"]+)\"").Groups[1].Value;
                if (id.Length == 0 || name.Length == 0 || id == "228980" || name.Contains("Redistributable") || name.StartsWith("Proton")
                    || name.StartsWith("Steam Linux Runtime") || name.StartsWith("Steamworks")) continue;
                // Pas encore fini de télécharger (StateFlags sans le bit 4 « installé ») : il arrivera quand ce sera prêt.
                if (int.TryParse(Regex.Match(text, "\"StateFlags\"\\s+\"(\\d+)\"").Groups[1].Value, out int state) && (state & 4) == 0) continue;
                yield return new GameEntry
                {
                    Id = "steam:" + id, Name = name, Source = "Steam", Launch = "steam://rungameid/" + id,
                    Cover = SteamCover(steam, id), SteamMinutes = playtime.TryGetValue(id, out var t) ? t : 0,
                };
            }
        }
    }

    private static string? SteamCover(string steam, string id)
    {
        string cache = Path.Combine(steam, @"appcache\librarycache");
        string old = Path.Combine(cache, $"{id}_library_600x900.jpg");
        if (File.Exists(old)) return old;
        string folder = Path.Combine(cache, id);
        if (!Directory.Exists(folder)) return File.Exists(Path.Combine(cache, $"{id}_header.jpg")) ? Path.Combine(cache, $"{id}_header.jpg") : null;
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        return Directory.EnumerateFiles(folder, "library_600x900*.jpg", options).FirstOrDefault()
            ?? Directory.EnumerateFiles(folder, "header*.jpg", options).FirstOrDefault();
    }

    /// <summary>Temps de jeu Steam (minutes) par appid, lu dans localconfig.vdf de chaque compte du PC.</summary>
    private static Dictionary<string, long> SteamPlaytime(string steam)
    {
        var result = new Dictionary<string, long>();
        string userdata = Path.Combine(steam, "userdata");
        if (!Directory.Exists(userdata)) return result;
        foreach (var user in Directory.GetDirectories(userdata))
        {
            string file = Path.Combine(user, @"config\localconfig.vdf");
            if (!File.Exists(file)) continue;
            try
            {
                var root = Vdf.Parse(File.ReadAllText(file));
                var apps = Vdf.Find(root, "UserLocalConfigStore", "Software", "Valve", "Steam", "apps")
                        ?? Vdf.Find(root, "UserLocalConfigStore", "Software", "valve", "Steam", "apps");
                if (apps == null) continue;
                foreach (var (appId, node) in apps.Children)
                    if (node.Children.Count > 0 && node.Values.TryGetValue("Playtime", out var p) && long.TryParse(p, out long minutes))
                        result[appId] = Math.Max(result.GetValueOrDefault(appId), minutes);
            }
            catch { }
        }
        return result;
    }

    // ----- Epic -----

    private static IEnumerable<GameEntry> Epic()
    {
        string manifests = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");
        if (!Directory.Exists(manifests)) yield break;
        foreach (var file in Directory.GetFiles(manifests, "*.item"))
        {
            JsonElement root;
            try { root = JsonDocument.Parse(File.ReadAllText(file)).RootElement; } catch { continue; }
            string S(string key) => root.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            if (root.TryGetProperty("bIsIncompleteInstall", out var inc) && inc.ValueKind == JsonValueKind.True) continue;
            if (root.TryGetProperty("AppCategories", out var cats) && cats.ValueKind == JsonValueKind.Array
                && cats.EnumerateArray().Any(c => c.GetString() == "plugins")) continue;
            string name = S("DisplayName"), app = S("AppName");
            if (name.Length == 0 || app.Length == 0) continue;
            yield return new GameEntry
            {
                Id = "epic:" + app, Name = name, Source = "Epic",
                Launch = $"com.epicgames.launcher://apps/{S("CatalogNamespace")}%3A{S("CatalogItemId")}%3A{app}?action=launch&silent=true",
                ProcessName = Path.GetFileNameWithoutExtension(S("LaunchExecutable")),
                IconPath = S("InstallLocation").Length > 0 && S("LaunchExecutable").Length > 0
                    ? Path.Combine(S("InstallLocation"), S("LaunchExecutable")) : null,
            };
        }
    }

    // ----- Riot -----

    private static readonly Dictionary<string, (string Name, string Process)> RiotProducts = new()
    {
        ["valorant"] = ("VALORANT", "VALORANT-Win64-Shipping"),
        ["league_of_legends"] = ("League of Legends", "League of Legends"),
        ["bacon"] = ("Legends of Runeterra", "LoR"),
    };

    private static IEnumerable<GameEntry> Riot()
    {
        string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Riot Games");
        string installs = Path.Combine(data, "RiotClientInstalls.json");
        if (!File.Exists(installs)) yield break;
        string client = "";
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(installs));
            client = doc.RootElement.TryGetProperty("rc_default", out var rc) ? rc.GetString() ?? "" : "";
        }
        catch { }
        if (!File.Exists(client)) yield break;

        foreach (var (product, info) in RiotProducts)
        {
            string settings = Path.Combine(data, @$"Metadata\{product}.live\{product}.live.product_settings.yaml");
            if (!File.Exists(settings)) continue;
            yield return new GameEntry
            {
                Id = "riot:" + product, Name = info.Name, Source = "Riot", Launch = client,
                LaunchArgs = $"--launch-product={product} --launch-patchline=live", ProcessName = info.Process,
                IconPath = client,
            };
        }
    }
}

/// <summary>Jeu ajouté à la main (chemin de l'exe).</summary>
public sealed class CustomGame
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
}

/// <summary>Mini-lecteur du format texte de Steam (« clé » « valeur » et { … }).</summary>
internal sealed class Vdf
{
    public Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, Vdf> Children { get; } = new(StringComparer.OrdinalIgnoreCase);

    public static Vdf Parse(string text)
    {
        int i = 0;
        return ParseBlock(text, ref i);
    }

    private static Vdf ParseBlock(string text, ref int i)
    {
        var node = new Vdf();
        string? key = null;
        while (i < text.Length)
        {
            char c = text[i];
            if (c == '"')
            {
                string token = ReadString(text, ref i);
                if (key == null) key = token;
                else { node.Values[key] = token; key = null; }
            }
            else if (c == '{')
            {
                i++;
                var child = ParseBlock(text, ref i);
                if (key != null) node.Children[key] = child;
                key = null;
            }
            else if (c == '}') { i++; return node; }
            else i++;
        }
        return node;
    }

    private static string ReadString(string text, ref int i)
    {
        var sb = new System.Text.StringBuilder();
        i++; // guillemet ouvrant
        while (i < text.Length && text[i] != '"')
        {
            if (text[i] == '\\' && i + 1 < text.Length) { sb.Append(text[i + 1]); i += 2; continue; }
            sb.Append(text[i++]);
        }
        i++; // guillemet fermant
        return sb.ToString();
    }

    public static Vdf? Find(Vdf root, params string[] path)
    {
        var node = root;
        foreach (var key in path)
            if (!node.Children.TryGetValue(key, out node!)) return null;
        return node;
    }
}
