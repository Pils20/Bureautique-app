using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace BureautiqueApp.LocalAi;

/// <summary>Résultat d'un test de vitesse.</summary>
public class BenchResult
{
    public DateTime When { get; set; }
    public string Profile { get; set; } = "";
    public string Model { get; set; } = "";
    public int MoeCpuLayers { get; set; }
    public int PromptTokens { get; set; }
    public double PromptTps { get; set; }     // « lecture » : vitesse d'avalage du texte (ce qui compte pour lire un dossier)
    public int GenTokens { get; set; }
    public double GenTps { get; set; }        // « écriture » : vitesse de réponse
    public double FirstTokenSeconds { get; set; }
    public double VramGb { get; set; }

    public string Summary =>
        $"{When:dd/MM HH:mm} · {Profile} · couches CPU {MoeCpuLayers} · lecture {PromptTps:0} tok/s · écriture {GenTps:0.0} tok/s · 1er mot {FirstTokenSeconds:0.0} s" +
        (VramGb > 0 ? $" · VRAM {VramGb:0.0} Go" : "");
}

/// <summary>
/// Test de vitesse du modèle chargé : on lui fait lire ~3 000 tokens puis écrire ~250 tokens,
/// via l'API compatible OpenAI de LM Studio (en flux, pour mesurer le temps avant le premier mot).
/// </summary>
public static class LmBenchmark
{
    private static readonly HttpClient s_http = new() { Timeout = TimeSpan.FromMinutes(15) };

    public static async Task<BenchResult> RunAsync(int port, string model, Action<string> progress, CancellationToken ct)
    {
        string body = JsonSerializer.Serialize(new
        {
            model,
            messages = new object[]
            {
                new { role = "system", content = "Tu es un assistant de programmation. Réponds en français, brièvement." },
                new { role = "user", content = BuildPrompt() },
            },
            max_tokens = 250,
            temperature = 0.2,
            stream = true,
            stream_options = new { include_usage = true },
        });

        using var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{port}/v1/chat/completions")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "lmstudio");

        progress("Test en cours : le modèle lit ~3 000 tokens…");
        var clock = Stopwatch.StartNew();
        using var response = await s_http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            string err = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            throw new InvalidOperationException($"LM Studio a répondu {(int)response.StatusCode} : {Shorten(err)}");
        }

        double? firstToken = null;
        int chunks = 0, promptTokens = 0, completionTokens = 0;
        using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var reader = new StreamReader(stream);
        while (await reader.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
        {
            if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
            string data = line[5..].Trim();
            if (data == "[DONE]") break;
            ParseChunk(data, ref chunks, ref promptTokens, ref completionTokens, out bool hasText);
            if (hasText && firstToken == null)
            {
                firstToken = clock.Elapsed.TotalSeconds;
                progress($"Premier mot après {firstToken:0.0} s… le modèle écrit.");
            }
        }
        double total = clock.Elapsed.TotalSeconds;
        double ttft = firstToken ?? total;
        if (promptTokens == 0) promptTokens = BuildPrompt().Length / 4; // estimation si LM Studio ne donne pas le compte
        if (completionTokens == 0) completionTokens = chunks;

        return new BenchResult
        {
            When = DateTime.Now,
            Model = model,
            PromptTokens = promptTokens,
            PromptTps = ttft > 0 ? promptTokens / ttft : 0,
            GenTokens = completionTokens,
            GenTps = total - ttft > 0.05 ? completionTokens / (total - ttft) : 0,
            FirstTokenSeconds = ttft,
        };
    }

    /// <summary>Lit un morceau du flux : compte les morceaux de texte (réponse ou réflexion) et l'usage final.</summary>
    public static void ParseChunk(string json, ref int chunks, ref int promptTokens, ref int completionTokens, out bool hasText)
    {
        hasText = false;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("choices", out var choices) && choices.ValueKind == JsonValueKind.Array)
                foreach (var c in choices.EnumerateArray())
                    if (c.TryGetProperty("delta", out var delta))
                        foreach (var key in new[] { "content", "reasoning_content", "reasoning" })
                            if (delta.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String && v.GetString()!.Length > 0)
                            {
                                hasText = true;
                                chunks++;
                                break;
                            }
            if (root.TryGetProperty("usage", out var usage) && usage.ValueKind == JsonValueKind.Object)
            {
                if (usage.TryGetProperty("prompt_tokens", out var p) && p.TryGetInt32(out int pt)) promptTokens = pt;
                if (usage.TryGetProperty("completion_tokens", out var ctk) && ctk.TryGetInt32(out int cc)) completionTokens = cc;
            }
        }
        catch (JsonException)
        {
        }
    }

    /// <summary>Un faux fichier C# d'environ 3 000 tokens, différent à chaque fois (sinon LM Studio réutilise son cache).</summary>
    private static string BuildPrompt()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"// Test {Guid.NewGuid():N}");
        sb.AppendLine("Voici un fichier C# d'un jeu Godot. Résume en 3 points ce qu'il fait.");
        sb.AppendLine("```csharp");
        for (int i = 0; i < 45; i++)
        {
            sb.AppendLine($"public partial class Enemy{i} : CharacterBody2D");
            sb.AppendLine("{");
            sb.AppendLine($"    [Export] public float Speed = {100 + i * 7}f;");
            sb.AppendLine($"    [Export] public int Health = {3 + i % 5};");
            sb.AppendLine("    private Vector2 _direction = Vector2.Left;");
            sb.AppendLine("    public override void _PhysicsProcess(double delta)");
            sb.AppendLine("    {");
            sb.AppendLine($"        Velocity = _direction * Speed * (float)delta * {i % 3 + 1};");
            sb.AppendLine("        MoveAndSlide();");
            sb.AppendLine("        if (Health <= 0) QueueFree();");
            sb.AppendLine("    }");
            sb.AppendLine("}");
        }
        sb.AppendLine("```");
        return sb.ToString();
    }

    private static string Shorten(string s) => s.Length > 200 ? s[..200] + "…" : s;
}

/// <summary>
/// Calcul du réglage « Number of layers for which to force MoE weights onto CPU » de LM Studio.
/// Plus ce nombre est petit, plus il y a d'experts sur la carte graphique (plus rapide, mais plus de VRAM).
/// </summary>
public static class VramAdvisor
{
    public sealed record Advice(int Recommended, double ExpectedVramGb, double PerLayerGb, string Message);

    /// <param name="vramUsedGb">VRAM utilisée maintenant, modèle chargé.</param>
    /// <param name="vramTotalGb">VRAM de la carte (16 pour la RX 7800 XT).</param>
    /// <param name="marginGb">VRAM à laisser libre (YouTube, Windows, 2e écran…).</param>
    /// <param name="current">Valeur actuelle du réglage dans LM Studio.</param>
    /// <param name="max">Maximum du curseur (nombre de couches du modèle).</param>
    /// <param name="modelSizeGb">Taille du fichier du modèle.</param>
    public static Advice Compute(double vramUsedGb, double vramTotalGb, double marginGb, int current, int max, double modelSizeGb)
    {
        max = Math.Max(1, max);
        current = Math.Clamp(current, 0, max);
        // Une couche ≈ taille du modèle ÷ nombre de couches (un peu trop large : c'est voulu, ça garde de la marge).
        double perLayer = Math.Max(0.05, modelSizeGb / max);
        double budget = vramTotalGb - marginGb;
        double free = budget - vramUsedGb;

        int move = free >= 0 ? (int)Math.Floor(free / perLayer) : -(int)Math.Ceiling(-free / perLayer);
        int recommended = Math.Clamp(current - move, 0, max);
        int realMove = current - recommended;
        double expected = vramUsedGb + realMove * perLayer;

        string msg;
        if (realMove > 0)
            msg = $"Il reste {free:0.0} Go utilisables : mets {recommended} (au lieu de {current}) dans LM Studio → environ {expected:0.0} Go de VRAM, " +
                  $"{marginGb:0.0} Go restent libres.";
        else if (realMove < 0)
            msg = $"Trop juste : {vramUsedGb:0.0} Go utilisés pour {budget:0.0} Go permis. Remonte à {recommended} → environ {expected:0.0} Go.";
        else if (current == 0 && free > 0)
            msg = "Tous les experts sont déjà sur la carte graphique : rien à gagner ici.";
        else
            msg = $"Ton réglage ({current}) est déjà le bon pour {marginGb:0.0} Go de marge.";
        return new Advice(recommended, expected, perLayer, msg);
    }
}
