using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace BureautiqueApp.PcTools;

/// <summary>Une ligne du classement en ligne.</summary>
public sealed class LeaderboardEntry
{
    [JsonPropertyName("player")] public string Player { get; set; } = "";
    [JsonPropertyName("player_id")] public string PlayerId { get; set; } = "";
    [JsonPropertyName("score")] public double Score { get; set; }
    [JsonPropertyName("created_at")] public DateTime CreatedAt { get; set; }
}

/// <summary>
/// Classements en ligne partagés par tous les joueurs, stockés dans Supabase (base de données gratuite en ligne).
/// Un seul projet Supabase pour tous les jeux : chaque score a un « jeu » (ex. blopb-aim) et un « classement » (ex. Gridshot-Normal-30s).
/// La clé ci-dessous est la clé PUBLIQUE du projet (faite pour être dans une appli) : la base est protégée par ses règles
/// (lecture pour tous, ajout seulement, scores plafonnés, ni modification ni suppression).
/// </summary>
public static class Leaderboard
{
    // ===== À remplir une fois le projet Supabase créé (Project Settings → API) =====
    public const string ProjectUrl = "https://tqcbcszaanyvgrbqkbnj.supabase.co";
    public const string PublicKey = "sb_publishable_TQV1C4dwVSg-XNY6HX-g3A_RxL51xMz";   // clé publique : JAMAIS la clé secret / service_role ici
    // ===============================================================================

    public static bool IsConfigured => ProjectUrl.StartsWith("https://") && PublicKey.Length > 20;

    private static readonly HttpClient s_http = new() { Timeout = TimeSpan.FromSeconds(8) };

    private static HttpRequestMessage Request(HttpMethod method, string pathAndQuery)
    {
        var request = new HttpRequestMessage(method, ProjectUrl.TrimEnd('/') + "/rest/v1/" + pathAndQuery);
        request.Headers.Add("apikey", PublicKey);
        // L'ancienne clé « anon » est un jeton à envoyer aussi en Authorization ; la nouvelle clé « publishable » non.
        if (PublicKey.StartsWith("eyJ")) request.Headers.Add("Authorization", "Bearer " + PublicKey);
        return request;
    }

    /// <summary>Envoie un score. Renvoie null si c'est bon, sinon le message d'erreur.</summary>
    public static async Task<string?> SubmitAsync(string game, string board, string player, Guid playerId, double score, int seconds)
    {
        if (!IsConfigured) return "classement en ligne pas encore configuré";
        try
        {
            var body = JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["game"] = game, ["board"] = board, ["player"] = player, ["player_id"] = playerId.ToString(),
                ["score"] = Math.Round(score, 1), ["seconds"] = seconds,
            });
            using var request = Request(HttpMethod.Post, "scores");
            request.Headers.Add("Prefer", "return=minimal");
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            using var response = await s_http.SendAsync(request);
            if (response.IsSuccessStatusCode) return null;
            string text = await response.Content.ReadAsStringAsync();
            return (int)response.StatusCode is 401 or 403 or 400 ? "score refusé par le serveur (" + Short(text) + ")" : "erreur " + (int)response.StatusCode;
        }
        catch (Exception ex) { return ex is TaskCanceledException ? "pas de réponse (connexion ?)" : ex.Message; }
    }

    /// <summary>Meilleur score de chaque joueur pour ce classement, du meilleur au moins bon.</summary>
    public static async Task<List<LeaderboardEntry>?> TopAsync(string game, string board, int limit = 50)
    {
        if (!IsConfigured) return null;
        try
        {
            string q = $"leaderboard?select=player,player_id,score,created_at&game=eq.{Uri.EscapeDataString(game)}&board=eq.{Uri.EscapeDataString(board)}&order=score.desc,created_at.asc&limit={limit}";
            using var request = Request(HttpMethod.Get, q);
            using var response = await s_http.SendAsync(request);
            if (!response.IsSuccessStatusCode) return null;
            return JsonSerializer.Deserialize<List<LeaderboardEntry>>(await response.Content.ReadAsStringAsync()) ?? new();
        }
        catch { return null; }
    }

    /// <summary>Rang d'un score (1 = premier) : nombre de joueurs qui font mieux, + 1.</summary>
    public static async Task<int?> RankAsync(string game, string board, double score)
    {
        if (!IsConfigured) return null;
        try
        {
            string s = Math.Round(score, 1).ToString(CultureInfo.InvariantCulture);
            string q = $"leaderboard?select=player_id&game=eq.{Uri.EscapeDataString(game)}&board=eq.{Uri.EscapeDataString(board)}&score=gt.{s}";
            using var request = Request(HttpMethod.Head, q);
            request.Headers.Add("Prefer", "count=exact");
            using var response = await s_http.SendAsync(request);
            // Réponse : « Content-Range: */12 » → 12 joueurs devant.
            // (lu « brut » : .NET ne reconnaît pas ce format sans unité)
            string? range = null;
            if (response.Content.Headers.NonValidated.TryGetValues("Content-Range", out var c)) range = c.ToString();
            else if (response.Headers.NonValidated.TryGetValues("Content-Range", out var h)) range = h.ToString();
            if (range != null && int.TryParse(range[(range.IndexOf('/') + 1)..].Trim(), out int better)) return better + 1;
            return null;
        }
        catch { return null; }
    }

    private static string Short(string text) => text.Length > 80 ? text[..80] + "…" : text;
}
