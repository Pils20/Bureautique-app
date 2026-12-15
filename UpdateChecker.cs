using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;

namespace BureautiqueApp;

public enum UpdateState { Unknown, Checking, UpToDate, Available, Installing, Error }

/// <summary>
/// Vérifie sur GitHub si une version plus récente du launcher existe.
/// À la compilation, le numéro du commit Git est gravé dans l'exe (voir BureautiqueApp.csproj).
/// À chaque push sur main, GitHub construit l'exe tout seul et le publie en « release »
/// (.github/workflows/release.yml). On compare donc notre commit à celui de la dernière release :
/// s'il est plus récent, UpdateInstaller peut télécharger la release et remplacer l'appli.
/// Pas de compte ni de mot de passe : ça marche parce que le dépôt est public.
/// </summary>
public static class UpdateChecker
{
    public const string Repo = "Pils20/Bureautique-app";
    public const string Branch = "main";
    public const string AssetName = "BlopbLauncher-portable.zip";
    public static string RepoUrl => $"https://github.com/{Repo}";
    public static string CommitsUrl => $"{RepoUrl}/commits/{Branch}";

    internal static string ApiBase = "https://api.github.com";   // modifiable pour les tests

    internal static readonly HttpClient Http = CreateClient();

    public static UpdateState State { get; private set; } = UpdateState.Unknown;
    /// <summary>Petite précision sous le statut (« 3 nouveautés », raison d'une erreur…).</summary>
    public static string Detail { get; private set; } = "";
    public static DateTime? LastCheck { get; private set; }

    /// <summary>Lien de téléchargement de la nouvelle version (null si aucune n'est prête).</summary>
    public static string? DownloadUrl { get; private set; }
    public static long DownloadSize { get; private set; }

    /// <summary>Levé sur le thread de l'interface à chaque changement d'état.</summary>
    public static event Action? Changed;

    /// <summary>Commit à partir duquel cet exe a été compilé (null si compilé hors de Git).</summary>
    public static string? LocalSha { get; } = ReadLocalSha();

    public static string ShortSha => LocalSha is { Length: >= 7 } s ? s[..7] : "?";

    /// <summary>Version lisible : « v2026.12.14 » (date de compilation).</summary>
    public static string Version
    {
        get
        {
            var v = typeof(UpdateChecker).Assembly.GetName().Version;
            return v == null || v.Major < 2000 ? "dev" : $"v{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    /// <summary>Nouveautés de la mise à jour disponible (1re ligne de chaque commit, du plus ancien au plus récent).</summary>
    public static List<string> Changes { get; private set; } = new();

    /// <summary>Lancé depuis Visual Studio (Debug) : on ne remplace pas les fichiers, on fait un Pull.</summary>
    public static bool IsDevBuild { get; } =
#if DEBUG
        true;
#else
        false;
#endif

    private static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("BlopbLauncher");   // GitHub refuse les requêtes sans User-Agent
        http.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
        return http;
    }

    private static string? ReadLocalSha()
    {
        var asm = typeof(UpdateChecker).Assembly;
        foreach (var meta in asm.GetCustomAttributes<AssemblyMetadataAttribute>())
            if (meta.Key == "CommitSha" && IsSha(meta.Value)) return meta.Value;

        // Repli : le SDK .NET 8 ajoute souvent « +commit » à la version informative.
        string? info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        int plus = info?.IndexOf('+') ?? -1;
        if (info != null && plus >= 0 && IsSha(info[(plus + 1)..])) return info[(plus + 1)..];
        return null;
    }

    private static bool IsSha(string? s) => s is { Length: >= 7 and <= 40 } && s.All(Uri.IsHexDigit);

    /// <summary>Lance une vérification (ignorée si une vérification ou une installation est en cours).</summary>
    public static async Task CheckAsync()
    {
        if (State is UpdateState.Checking or UpdateState.Installing) return;
        Set(UpdateState.Checking, "");
        var result = await QueryAsync();
        DownloadUrl = result.Url;
        DownloadSize = result.Size;
        LastCheck = DateTime.Now;
        Set(result.State, result.Detail);
    }

    internal static void Set(UpdateState state, string detail)
    {
        State = state;
        Detail = detail;
        Changed?.Invoke();
    }

    private static async Task<JsonDocument?> GetJsonAsync(string url, Func<HttpStatusCode, bool>? allowed = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await Http.SendAsync(request);
        if (response.IsSuccessStatusCode) return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        if (allowed?.Invoke(response.StatusCode) == true) return null;
        throw new GitHubException(response.StatusCode);
    }

    private sealed class GitHubException(HttpStatusCode code) : Exception
    {
        public HttpStatusCode Code { get; } = code;
    }

    internal record Result(UpdateState State, string Detail, string? Url = null, long Size = 0);

    internal static async Task<Result> QueryAsync()
    {
        if (LocalSha == null) return new(UpdateState.Error, "Version inconnue (compilée hors de Git)");
        try
        {
            // 1. Dernière version prête (construite par GitHub). Aucune encore ? On compare à main.
            string target = Branch;
            string? url = null;
            long size = 0;
            using (var release = await GetJsonAsync($"{ApiBase}/repos/{Repo}/releases/latest", c => c == HttpStatusCode.NotFound))
            {
                if (release != null)
                {
                    var root = release.RootElement;
                    string commitish = root.TryGetProperty("target_commitish", out var t) ? t.GetString() ?? "" : "";
                    if (IsSha(commitish)) target = commitish;
                    if (root.TryGetProperty("assets", out var assets))
                        foreach (var asset in assets.EnumerateArray())
                            if (asset.TryGetProperty("name", out var n) && n.GetString() == AssetName)
                            {
                                url = asset.GetProperty("browser_download_url").GetString();
                                size = asset.TryGetProperty("size", out var sz) ? sz.GetInt64() : 0;
                            }
                }
            }

            if (string.Equals(target, LocalSha, StringComparison.OrdinalIgnoreCase))
                return new(UpdateState.UpToDate, "");

            // 2. Combien de commits la version en ligne a-t-elle en plus de la nôtre ?
            using var compare = await GetJsonAsync($"{ApiBase}/repos/{Repo}/compare/{LocalSha}...{target}",
                                                   c => c == HttpStatusCode.NotFound);
            if (compare == null)
            {
                // Soit le dépôt est privé/introuvable, soit notre commit n'a jamais été envoyé (push).
                using var repo = await GetJsonAsync($"{ApiBase}/repos/{Repo}", c => c == HttpStatusCode.NotFound);
                return repo == null
                    ? new(UpdateState.Error, "Dépôt GitHub introuvable ou privé")
                    : new(UpdateState.UpToDate, "Version locale plus récente");
            }

            int newCommits = compare.RootElement.TryGetProperty("ahead_by", out var ahead) && ahead.TryGetInt32(out int n2) ? n2 : 0;
            if (newCommits <= 0) return new(UpdateState.UpToDate, "");

            var changes = new List<string>();
            if (compare.RootElement.TryGetProperty("commits", out var commits))
                foreach (var c in commits.EnumerateArray())
                {
                    string message = c.TryGetProperty("commit", out var info) && info.TryGetProperty("message", out var m) ? m.GetString() ?? "" : "";
                    string title = message.Split('\n')[0].Trim();
                    if (title.Length > 0 && !title.StartsWith("Merge", StringComparison.Ordinal)) changes.Add(title);
                }
            Changes = changes.TakeLast(15).ToList();

            string detail = newCommits == 1 ? "1 nouveauté sur GitHub" : $"{newCommits} nouveautés sur GitHub";
            if (target == Branch) url = null;   // pas encore d'exe prêt pour ces nouveautés
            return new(UpdateState.Available, detail, url, size);
        }
        catch (GitHubException e) when (e.Code is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
        {
            return new(UpdateState.Error, "GitHub limite les vérifications, réessaie plus tard");
        }
        catch (GitHubException e) { return new(UpdateState.Error, $"GitHub ne répond pas (erreur {(int)e.Code})"); }
        catch (HttpRequestException) { return new(UpdateState.Error, "Pas de connexion Internet"); }
        catch (TaskCanceledException) { return new(UpdateState.Error, "GitHub ne répond pas"); }
        catch (Exception e) when (e is JsonException or InvalidOperationException or System.Collections.Generic.KeyNotFoundException)
        {
            return new(UpdateState.Error, "Réponse de GitHub illisible");
        }
    }
}
