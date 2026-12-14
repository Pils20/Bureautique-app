using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace BureautiqueApp.LocalAi;

/// <summary>Un modèle téléchargé dans LM Studio.</summary>
public sealed record LmModel(string Key, string Display, long SizeBytes, string Params, string Quant,
                             int MaxContext, string Arch, string Path = "")
{
    public string SizeText => SizeBytes > 0 ? $"{SizeBytes / 1e9:0.0} Go" : "";
}

/// <summary>Un modèle chargé en mémoire (contexte null = inconnu).</summary>
public sealed record LmLoaded(string Key, int? Context);

/// <summary>Résultat d'une commande lms.</summary>
public sealed record LmsResult(int ExitCode, string Output)
{
    public bool Ok => ExitCode == 0;
}

/// <summary>
/// Parle à LM Studio : son serveur HTTP local (état, modèle chargé) et son outil <c>lms</c>
/// (liste des modèles, chargement / déchargement avec le bon contexte, démarrage du serveur).
/// </summary>
public sealed partial class LmStudioService
{
    private static readonly HttpClient s_http = new() { Timeout = TimeSpan.FromSeconds(2) };
    private bool _v0Missing; // vieille / future version sans /api/v0 → on passe par « lms ps »

    public int Port { get; set; } = 1234;
    public string LmsCustomPath { get; set; } = "";

    public string? LmsPath => LocalAiLauncher.FindLms(LmsCustomPath);

    private string BaseUrl => $"http://127.0.0.1:{Port}";

    /// <summary>Le serveur local répond-il ?</summary>
    public async Task<bool> IsServerUpAsync(CancellationToken ct = default)
    {
        try
        {
            using var r = await s_http.GetAsync(BaseUrl + "/v1/models", ct).ConfigureAwait(false);
            return r.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Modèles actuellement chargés (via HTTP si possible : bien plus léger que lancer lms).</summary>
    public async Task<List<LmLoaded>> GetLoadedAsync(CancellationToken ct = default)
    {
        if (!_v0Missing)
        {
            try
            {
                using var r = await s_http.GetAsync(BaseUrl + "/api/v0/models", ct).ConfigureAwait(false);
                if (r.IsSuccessStatusCode)
                    return ParseV0Loaded(await r.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
                if ((int)r.StatusCode == 404) _v0Missing = true;
            }
            catch
            {
                return new();
            }
        }
        // Sans /api/v0 : « lms ps » au plus toutes les 10 s (lancer lms coûte plus cher qu'une requête HTTP).
        if (DateTime.UtcNow - _psTime < TimeSpan.FromSeconds(10)) return _psCache;
        var ps = await RunAsync("ps --json", TimeSpan.FromSeconds(15), null, ct).ConfigureAwait(false);
        _psCache = ps.Ok ? ParsePs(ps.Output) : new();
        _psTime = DateTime.UtcNow;
        return _psCache;
    }

    private List<LmLoaded> _psCache = new();
    private DateTime _psTime = DateTime.MinValue;

    /// <summary>Après un chargement / déchargement : la prochaine lecture doit être fraîche.</summary>
    public void InvalidateLoaded() => _psTime = DateTime.MinValue;

    /// <summary>Tous les modèles téléchargés (lms ls --json), embeddings exclus.</summary>
    public async Task<List<LmModel>> ListModelsAsync(CancellationToken ct = default)
    {
        var r = await RunAsync("ls --json", TimeSpan.FromSeconds(30), null, ct).ConfigureAwait(false);
        return r.Ok ? ParseLs(r.Output) : new();
    }

    public Task<LmsResult> StartServerAsync(CancellationToken ct = default) =>
        RunAsync($"server start --port {Port}", TimeSpan.FromSeconds(60), null, ct);

    public Task<LmsResult> StopServerAsync(CancellationToken ct = default) =>
        RunAsync("server stop", TimeSpan.FromSeconds(30), null, ct);

    public Task<LmsResult> UnloadAllAsync(CancellationToken ct = default)
    {
        InvalidateLoaded();
        return RunAsync("unload --all", TimeSpan.FromSeconds(60), null, ct);
    }

    /// <summary>
    /// Bascule de modèle : serveur allumé → tout décharger → charger <paramref name="key"/> avec ce contexte.
    /// Les autres réglages (GPU, experts sur le CPU, Flash Attention…) viennent de ceux enregistrés pour ce modèle dans LM Studio.
    /// </summary>
    public async Task<LmsResult> SwitchModelAsync(string key, int context, Action<string> progress, CancellationToken ct)
    {
        if (!await IsServerUpAsync(ct).ConfigureAwait(false))
        {
            progress("Démarrage du serveur LM Studio…");
            var s = await StartServerAsync(ct).ConfigureAwait(false);
            if (!s.Ok) return s;
        }
        progress("Déchargement du modèle actuel…");
        await UnloadAllAsync(ct).ConfigureAwait(false);
        progress($"Chargement de {key} ({context:N0} tokens)… ça peut prendre une minute.");
        InvalidateLoaded();
        return await RunAsync($"load {Arg(key)} --context-length {context} -y", TimeSpan.FromMinutes(15),
                              line => progress("Chargement : " + line), ct).ConfigureAwait(false);
    }

    private static string Arg(string s) => "\"" + s.Replace("\"", "") + "\"";

    /// <summary>
    /// Lance lms sans fenêtre. <paramref name="onLine"/> reçoit chaque ligne (les barres de progression
    /// qui se réécrivent avec \r comptent aussi comme des lignes).
    /// </summary>
    public async Task<LmsResult> RunAsync(string args, TimeSpan timeout, Action<string>? onLine, CancellationToken ct)
    {
        string? lms = LmsPath;
        if (lms == null) return new LmsResult(-1, "lms.exe introuvable (ouvre LM Studio au moins une fois).");

        var psi = new ProcessStartInfo(lms, args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        psi.Environment["NO_COLOR"] = "1";
        psi.Environment["FORCE_COLOR"] = "0";

        Process process;
        try
        {
            process = Process.Start(psi) ?? throw new InvalidOperationException();
        }
        catch (Exception ex)
        {
            return new LmsResult(-1, ex.Message);
        }

        using (process)
        {
            var all = new StringBuilder();
            var readOut = Pump(process.StandardOutput, all, onLine);
            var readErr = Pump(process.StandardError, all, onLine);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(timeout);
            try
            {
                await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
                await Task.WhenAll(readOut, readErr).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(true); } catch { }
                return new LmsResult(-2, ct.IsCancellationRequested ? "Annulé." : "lms ne répond plus (délai dépassé).");
            }
            lock (all) return new LmsResult(process.ExitCode, all.ToString());
        }
    }

    private static async Task Pump(System.IO.StreamReader reader, StringBuilder all, Action<string>? onLine)
    {
        var buffer = new char[4096];
        var line = new StringBuilder();
        int n;
        while ((n = await reader.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) > 0)
        {
            lock (all) all.Append(buffer, 0, n);
            if (onLine == null) continue;
            for (int i = 0; i < n; i++)
            {
                char c = buffer[i];
                if (c == '\r' || c == '\n')
                {
                    string text = StripAnsi(line.ToString()).Trim();
                    if (text.Length > 0) onLine(text);
                    line.Clear();
                }
                else line.Append(c);
            }
        }
        if (onLine != null)
        {
            string last = StripAnsi(line.ToString()).Trim();
            if (last.Length > 0) onLine(last);
        }
    }

    [GeneratedRegex(@"\x1B\[[0-9;?]*[ -/]*[@-~]")]
    private static partial Regex AnsiRegex();

    public static string StripAnsi(string s) => AnsiRegex().Replace(s, "");

    // =====================================================================
    //  Lecture des réponses JSON (prudente : les noms de champs changent selon les versions)
    // =====================================================================

    /// <summary>Le JSON commence parfois après une ligne d'avertissement : on part du premier [ ou {.</summary>
    private static JsonDocument? ParseJson(string text)
    {
        int i = text.IndexOfAny(new[] { '[', '{' });
        if (i < 0) return null;
        try { return JsonDocument.Parse(text[i..]); } catch { return null; }
    }

    private static IEnumerable<JsonElement> Items(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Array) return root.EnumerateArray();
        foreach (var name in new[] { "data", "models" })
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var arr) && arr.ValueKind == JsonValueKind.Array)
                return arr.EnumerateArray();
        return Array.Empty<JsonElement>();
    }

    private static string? Str(JsonElement e, params string[] names)
    {
        foreach (var n in names)
            if (e.TryGetProperty(n, out var v))
            {
                if (v.ValueKind == JsonValueKind.String) return v.GetString();
                if (v.ValueKind == JsonValueKind.Number) return v.ToString();
                if (v.ValueKind == JsonValueKind.Object && v.TryGetProperty("name", out var nm) && nm.ValueKind == JsonValueKind.String)
                    return nm.GetString(); // ex. "quantization": { "name": "Q4_K_M", "bits": 4 }
            }
        return null;
    }

    private static long? Num(JsonElement e, params string[] names)
    {
        foreach (var n in names)
            if (e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out long l))
                return l;
        return null;
    }

    /// <summary>Contexte chargé : le premier nombre dont le nom contient « context » mais pas « max ».</summary>
    private static int? LoadedContext(JsonElement e)
    {
        foreach (var p in e.EnumerateObject())
        {
            string n = p.Name.ToLowerInvariant();
            if (n.Contains("context") && !n.Contains("max") && p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt32(out int v))
                return v;
        }
        // Parfois rangé dans un sous-objet « config » / « loadConfig ».
        foreach (var sub in new[] { "config", "loadConfig", "load_config" })
            if (e.TryGetProperty(sub, out var c) && c.ValueKind == JsonValueKind.Object)
            {
                var v = LoadedContext(c);
                if (v != null) return v;
            }
        return null;
    }

    [GeneratedRegex(@"(?i)\b(I?Q\d(?:_[A-Z0-9]+)*|F16|BF16|F32|MXFP4)\b")]
    private static partial Regex QuantRegex();

    public static List<LmModel> ParseLs(string json)
    {
        var list = new List<LmModel>();
        using var doc = ParseJson(json);
        if (doc == null) return list;
        foreach (var m in Items(doc.RootElement))
        {
            if (m.ValueKind != JsonValueKind.Object) continue;
            string type = (Str(m, "type") ?? "llm").ToLowerInvariant();
            if (type.Contains("embed")) continue;
            string? key = Str(m, "modelKey", "model_key", "id", "path");
            if (string.IsNullOrWhiteSpace(key)) continue;
            string path = Str(m, "path") ?? key;
            string quant = Str(m, "quantization", "quant") ?? "";
            if (quant.Length == 0)
            {
                var q = QuantRegex().Match(path);
                if (q.Success) quant = q.Value.ToUpperInvariant();
            }
            list.Add(new LmModel(
                key,
                Str(m, "displayName", "display_name", "name") ?? key,
                Num(m, "sizeBytes", "size_bytes", "size") ?? 0,
                Str(m, "paramsString", "params", "parameters") ?? "",
                quant,
                (int)(Num(m, "maxContextLength", "max_context_length") ?? 0),
                Str(m, "architecture", "arch") ?? "",
                path));
        }
        return list.OrderBy(m => m.Display, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static List<LmLoaded> ParsePs(string json)
    {
        var list = new List<LmLoaded>();
        using var doc = ParseJson(json);
        if (doc == null) return list;
        foreach (var m in Items(doc.RootElement))
        {
            if (m.ValueKind != JsonValueKind.Object) continue;
            string? key = Str(m, "modelKey", "model_key", "identifier", "id", "path");
            if (!string.IsNullOrWhiteSpace(key)) list.Add(new LmLoaded(key, LoadedContext(m)));
        }
        return list;
    }

    public static List<LmLoaded> ParseV0Loaded(string json)
    {
        var list = new List<LmLoaded>();
        using var doc = ParseJson(json);
        if (doc == null) return list;
        foreach (var m in Items(doc.RootElement))
        {
            if (m.ValueKind != JsonValueKind.Object) continue;
            if (!string.Equals(Str(m, "state"), "loaded", StringComparison.OrdinalIgnoreCase)) continue;
            string? key = Str(m, "id", "modelKey");
            if (!string.IsNullOrWhiteSpace(key)) list.Add(new LmLoaded(key, LoadedContext(m)));
        }
        return list;
    }

    /// <summary>Même modèle ? (LM Studio ajoute parfois « :2 » ou l'éditeur devant le nom.)</summary>
    public static bool SameModel(string a, string b)
    {
        static string Norm(string s)
        {
            s = s.Trim().ToLowerInvariant();
            int colon = s.LastIndexOf(':');
            if (colon > 0 && int.TryParse(s[(colon + 1)..], out _)) s = s[..colon];
            return s;
        }
        string x = Norm(a), y = Norm(b);
        if (x == y) return true;
        string xs = x[(x.LastIndexOf('/') + 1)..], ys = y[(y.LastIndexOf('/') + 1)..];
        return xs == ys && (!x.Contains('/') || !y.Contains('/'));
    }
}
