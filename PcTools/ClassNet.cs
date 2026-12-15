using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace BureautiqueApp.PcTools;

/// <summary>Réglages « Ma classe » enregistrés avec la config (le compte est anonyme : aucun e-mail, aucun mot de passe).</summary>
public sealed class ClassSettings
{
    public bool SetupDone { get; set; }
    public bool SetupDismissed { get; set; }            // « Plus tard » au premier lancement
    public string ClassCode { get; set; } = "";
    public string Name { get; set; } = "";
    public AvatarData Avatar { get; set; } = new();
    public bool Discreet { get; set; }
    public bool AutoWork { get; set; } = true;          // compter tout seul quand une appli de travail est au premier plan
    /// <summary>Applis de travail : liste commune gérée par le dev (copie locale de celle du serveur).</summary>
    public List<string> WorkApps { get; set; } = new(WorkTracker.DefaultApps);
    /// <summary>Ma maison (copie locale ; le serveur garde l'officielle).</summary>
    public HouseState House { get; set; } = new();
    /// <summary>Rappel de pause : toutes les BreakEvery minutes d'activité, propose BreakMinutes de pause.</summary>
    public bool BreakReminder { get; set; } = true;
    public int BreakEvery { get; set; } = 60;
    public int BreakMinutes { get; set; } = 5;
    /// <summary>Bonus code : +5 points toutes les 10 lignes de C# ajoutées sans erreur de syntaxe.</summary>
    public bool CodeBonus { get; set; } = true;
    public List<string> CodeFolders { get; set; } = new();
    public string UserId { get; set; } = "";             // compte anonyme de CE PC
    public string ProfileId { get; set; } = "";          // perso utilisé (celui d'un autre PC si ce PC y est lié)
    public string RefreshToken { get; set; } = "";       // jeton de session du compte anonyme (propre à ce PC)
}

/// <summary>Un membre de la classe, tel que le serveur le renvoie (statut masqué si « mode discret »).</summary>
public sealed class ClassMember
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("avatar")] public JsonElement Avatar { get; set; }
    [JsonPropertyName("stats")] public JsonElement Stats { get; set; }
    [JsonPropertyName("points")] public int Points { get; set; }
    [JsonPropertyName("total_seconds")] public int TotalSeconds { get; set; }
    [JsonPropertyName("today_seconds")] public int TodaySeconds { get; set; }
    [JsonPropertyName("week_seconds")] public int WeekSeconds { get; set; }
    [JsonPropertyName("created_at")] public DateTime CreatedAt { get; set; }
    [JsonPropertyName("discreet")] public bool Discreet { get; set; }
    [JsonPropertyName("last_seen")] public DateTime? LastSeen { get; set; }
    [JsonPropertyName("online_since")] public DateTime? OnlineSince { get; set; }
    [JsonPropertyName("working")] public bool? Working { get; set; }
    [JsonPropertyName("house")] public JsonElement House { get; set; }
    [JsonPropertyName("cleaned")] public List<string>? Cleaned { get; set; }

    public HouseState GetHouse() => PcTools.HouseState.From(House);

    /// <summary>En ligne = un signe de vie depuis moins de 3 minutes.</summary>
    public bool Online => LastSeen is { } seen && DateTime.UtcNow - seen.ToUniversalTime() < TimeSpan.FromMinutes(3);

    public AvatarData AvatarData()
    {
        try { return Avatar.ValueKind == JsonValueKind.Object ? Avatar.Deserialize<AvatarData>() ?? new() : new(); }
        catch { return new(); }
    }
}

public sealed class ShopItem
{
    [JsonPropertyName("item")] public string Item { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("slot")] public string Slot { get; set; } = "";
    [JsonPropertyName("price")] public int Price { get; set; }
}

/// <summary>Mon profil côté serveur (points et objets achetés : le serveur seul les change).</summary>
public sealed class MyProfile
{
    [JsonPropertyName("points")] public int Points { get; set; }
    [JsonPropertyName("total_seconds")] public int TotalSeconds { get; set; }
    [JsonPropertyName("owned")] public List<string> Owned { get; set; } = new();
    [JsonPropertyName("cleaned")] public List<string> Cleaned { get; set; } = new();
    [JsonPropertyName("house")] public JsonElement House { get; set; }
}

/// <summary>Un perso vu par le dev (toutes classes).</summary>
public sealed class DevProfile
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("class_code")] public string ClassCode { get; set; } = "";
    [JsonPropertyName("points")] public int Points { get; set; }
    [JsonPropertyName("total_seconds")] public int TotalSeconds { get; set; }
    [JsonPropertyName("today_seconds")] public int TodaySeconds { get; set; }
    [JsonPropertyName("last_seen")] public DateTime? LastSeen { get; set; }
    [JsonPropertyName("created_at")] public DateTime CreatedAt { get; set; }
    [JsonPropertyName("avatar")] public JsonElement Avatar { get; set; }
    [JsonPropertyName("owned")] public int Owned { get; set; }
    [JsonPropertyName("devices")] public int Devices { get; set; }

    public bool Online => LastSeen is { } seen && DateTime.UtcNow - seen.ToUniversalTime() < TimeSpan.FromMinutes(3);

    public AvatarData AvatarData()
    {
        try { return Avatar.ValueKind == JsonValueKind.Object ? Avatar.Deserialize<AvatarData>() ?? new() : new(); }
        catch { return new(); }
    }
}

/// <summary>Un coin sale de Ma maison (toile d'araignée, meuble cassé…) et ce qu'il coûte à nettoyer.</summary>
public sealed class HouseSpot
{
    [JsonPropertyName("spot")] public string Spot { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("cost")] public int Cost { get; set; }
}

/// <summary>Un meuble ou une déco posé dans Ma maison (X, Y = coin haut-gauche dans la pièce de 1000 × 600).</summary>
public sealed class PlacedItem
{
    [JsonPropertyName("i")] public string I { get; set; } = "";
    [JsonPropertyName("x")] public double X { get; set; }
    [JsonPropertyName("y")] public double Y { get; set; }
    [JsonPropertyName("f")] public bool F { get; set; }   // retourné (miroir)
}

public sealed class HouseState
{
    [JsonPropertyName("placed")] public List<PlacedItem> Placed { get; set; } = new();

    public static HouseState From(JsonElement json)
    {
        try { return json.ValueKind == JsonValueKind.Object ? json.Deserialize<HouseState>() ?? new() : new(); }
        catch { return new(); }
    }
}

/// <summary>
/// Échanges avec le serveur commun (le projet Supabase du classement) pour « Ma classe ».
/// Chaque launcher a un compte anonyme : il ne peut modifier que son propre profil ;
/// le temps de travail et les points ne sont ajoutés que par le serveur.
/// </summary>
public static class ClassNet
{
    public static ClassSettings Settings { get; set; } = new();

    /// <summary>Le jeton de session a changé : la config doit être enregistrée.</summary>
    public static event Action? SaveNeeded;
    public static void RaiseSaveNeeded() => SaveNeeded?.Invoke();

    private static readonly HttpClient s_http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private static readonly SemaphoreSlim s_auth = new(1, 1);
    private static string? s_access;
    private static DateTime s_accessUntil;

    public static bool Ready => Leaderboard.IsConfigured && Settings.SetupDone;

    /// <summary>Id du perso de ce PC (celui d'un autre PC si ce PC y est lié).</summary>
    public static string MyId => Settings.ProfileId.Length > 0 ? Settings.ProfileId : Settings.UserId;

    private static bool s_profileIdChecked;

    /// <summary>Demande au serveur quel perso utilise ce PC (une fois par lancement ; sans le script v3 : le sien).</summary>
    private static async Task EnsureProfileIdAsync()
    {
        if (s_profileIdChecked) return;
        var (ok, text) = await CallAsync(HttpMethod.Post, "rpc/my_profile_id", "{}");
        if (!ok && !text.Contains("my_profile_id") && !text.Contains("Could not find")) return;   // panne : on réessaiera
        s_profileIdChecked = true;
        string id = ok ? text.Trim().Trim('"') : "";
        if (id == "null") id = "";
        if (id != Settings.ProfileId) { Settings.ProfileId = id == Settings.UserId ? "" : id; SaveNeeded?.Invoke(); }
    }
    public static string LastError { get; private set; } = "";

    // =====================================================================
    //  Session (compte anonyme)
    // =====================================================================

    private static async Task<bool> EnsureSessionAsync()
    {
        if (s_access != null && DateTime.UtcNow < s_accessUntil) return true;
        await s_auth.WaitAsync();
        try
        {
            if (s_access != null && DateTime.UtcNow < s_accessUntil) return true;
            JsonNode? session = null;
            if (Settings.RefreshToken.Length > 0)
            {
                session = await AuthAsync("token?grant_type=refresh_token", new JsonObject { ["refresh_token"] = Settings.RefreshToken });
                // Pas de réseau : on réessaiera plus tard (surtout ne pas recréer un compte, on perdrait ses points).
                if (session == null && !s_rejected) return false;
            }
            if (session == null)
                session = await AuthAsync("signup", new JsonObject());   // tout premier lancement : compte anonyme
            if (session == null) return false;

            s_access = session["access_token"]?.GetValue<string>();
            int expires = session["expires_in"]?.GetValue<int>() ?? 3600;
            s_accessUntil = DateTime.UtcNow.AddSeconds(Math.Max(60, expires - 120));
            Settings.RefreshToken = session["refresh_token"]?.GetValue<string>() ?? "";
            Settings.UserId = session["user"]?["id"]?.GetValue<string>() ?? Settings.UserId;
            SaveNeeded?.Invoke();
            return s_access != null;
        }
        finally { s_auth.Release(); }
    }

    private static bool s_rejected;   // le serveur a refusé (jeton invalide), ce n'est pas une panne réseau

    private static async Task<JsonNode?> AuthAsync(string path, JsonObject body)
    {
        s_rejected = false;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Leaderboard.ProjectUrl.TrimEnd('/') + "/auth/v1/" + path);
            request.Headers.Add("apikey", Leaderboard.PublicKey);
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
            using var response = await s_http.SendAsync(request);
            string text = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                s_rejected = (int)response.StatusCode is 400 or 401 or 403;
                LastError = text.Contains("anonymous", StringComparison.OrdinalIgnoreCase)
                    ? "les comptes anonymes ne sont pas activés dans Supabase"
                    : "connexion refusée (" + (int)response.StatusCode + ")";
                return null;
            }
            return JsonNode.Parse(text);
        }
        catch (Exception ex) { LastError = ex is TaskCanceledException ? "pas de réponse du serveur" : ex.Message; return null; }
    }

    private static async Task<(bool Ok, string Text)> CallAsync(HttpMethod method, string pathAndQuery, string? json = null, string? prefer = null)
    {
        if (!Leaderboard.IsConfigured) return (false, "serveur non configuré");
        if (!await EnsureSessionAsync()) return (false, LastError);
        try
        {
            using var request = new HttpRequestMessage(method, Leaderboard.ProjectUrl.TrimEnd('/') + "/rest/v1/" + pathAndQuery);
            request.Headers.Add("apikey", Leaderboard.PublicKey);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", s_access);
            if (prefer != null) request.Headers.Add("Prefer", prefer);
            if (json != null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            using var response = await s_http.SendAsync(request);
            string text = await response.Content.ReadAsStringAsync();
            if ((int)response.StatusCode == 401) s_access = null;   // session expirée : on en reprendra une au prochain appel
            if (response.IsSuccessStatusCode) return (true, text);
            string message = text;
            try { message = JsonNode.Parse(text)?["message"]?.GetValue<string>() ?? text; } catch { }
            LastError = message;
            return (false, message);
        }
        catch (Exception ex)
        {
            LastError = ex is TaskCanceledException ? "pas de réponse du serveur" : ex.Message;
            return (false, LastError);
        }
    }

    // =====================================================================
    //  Profil
    // =====================================================================

    /// <summary>Crée ou met à jour mon profil (pseudo, classe, perso, records, mode discret). Null si c'est bon.</summary>
    public static async Task<string?> SaveProfileAsync(JsonObject? stats = null)
    {
        var s = Settings;
        if (!Leaderboard.IsConfigured) return "serveur non configuré";
        if (!await EnsureSessionAsync()) return LastError;
        await EnsureProfileIdAsync();
        var fields = new JsonObject
        {
            ["class_code"] = s.ClassCode, ["name"] = s.Name.Trim(), ["discreet"] = s.Discreet,
            ["avatar"] = JsonSerializer.SerializeToNode(s.Avatar),
        };
        if (stats != null) fields["stats"] = stats;

        var (ok, text) = await CallAsync(HttpMethod.Patch, $"profiles?id=eq.{MyId}", fields.ToJsonString(), "return=representation");
        if (ok && text.Trim() != "[]") return null;
        if (!ok) return text;

        fields["id"] = s.UserId;   // pas encore de profil : on le crée
        if (stats == null) fields["stats"] = new JsonObject();
        var (created, error) = await CallAsync(HttpMethod.Post, "profiles", fields.ToJsonString(), "return=minimal");
        return created ? null : error;
    }

    public static async Task<MyProfile?> GetMeAsync()
    {
        if (!Ready) return null;
        await EnsureProfileIdAsync();
        var (ok, text) = await CallAsync(HttpMethod.Get, $"profiles?id=eq.{MyId}&select=points,total_seconds,owned,cleaned,house");
        // Script class_v2.sql pas encore lancé : colonnes de la maison absentes, on fait sans.
        if (!ok && text.Contains("column", StringComparison.OrdinalIgnoreCase))
            (ok, text) = await CallAsync(HttpMethod.Get, $"profiles?id=eq.{MyId}&select=points,total_seconds,owned");
        if (!ok) return null;
        try { var list = JsonSerializer.Deserialize<List<MyProfile>>(text); return list is { Count: > 0 } ? list[0] : null; }
        catch { return null; }
    }

    /// <summary>Signe de vie : en ligne, et 1 minute de travail si working (le serveur vérifie et plafonne).</summary>
    public static async Task HeartbeatAsync(bool working)
    {
        if (!Ready) return;
        await CallAsync(HttpMethod.Post, "rpc/heartbeat", new JsonObject { ["p_working"] = working }.ToJsonString());
    }

    public static async Task<List<ClassMember>?> MembersAsync()
    {
        if (!Ready) return null;
        var (ok, text) = await CallAsync(HttpMethod.Get, "class_members?select=*&order=points.desc");
        if (!ok) return null;
        try { return JsonSerializer.Deserialize<List<ClassMember>>(text); } catch { return null; }
    }

    public static async Task<List<ShopItem>?> ShopAsync()
    {
        var (ok, text) = await CallAsync(HttpMethod.Get, "shop_items?select=*&order=slot.asc,price.asc");
        if (!ok) return null;
        try { return JsonSerializer.Deserialize<List<ShopItem>>(text); } catch { return null; }
    }

    /// <summary>Revend un objet au prix payé : renvoie les points, ou un message d'erreur.</summary>
    public static async Task<(int? Points, string? Error)> SellAsync(string item)
    {
        var (ok, text) = await CallAsync(HttpMethod.Post, "rpc/sell_item", new JsonObject { ["p_item"] = item }.ToJsonString());
        if (!ok) return (null, Friendly(text));
        return int.TryParse(text.Trim(), out int points) ? (points, null) : (null, null);
    }

    /// <summary>Prix payés (pour la revente) : objet → points. Null si injoignable.</summary>
    public static async Task<Dictionary<string, int>?> PurchasesAsync()
    {
        if (!Ready) return null;
        var (ok, text) = await CallAsync(HttpMethod.Get, "purchases?select=item,price");
        if (!ok) return null;
        try
        {
            var result = new Dictionary<string, int>();
            foreach (var row in JsonNode.Parse(text) as JsonArray ?? new JsonArray())
                if (row?["item"]?.GetValue<string>() is { } item) result[item] = row["price"]?.GetValue<int>() ?? 0;
            return result;
        }
        catch { return null; }
    }

    // =====================================================================
    //  Ma maison
    // =====================================================================

    public static async Task<List<HouseSpot>?> SpotsAsync()
    {
        var (ok, text) = await CallAsync(HttpMethod.Get, "house_spots?select=*");
        if (!ok) return null;
        try { return JsonSerializer.Deserialize<List<HouseSpot>>(text); } catch { return null; }
    }

    /// <summary>Nettoie un coin de la maison (payé en points) : renvoie les points restants, ou une erreur.</summary>
    public static async Task<(int? Points, string? Error)> CleanAsync(string spot)
    {
        var (ok, text) = await CallAsync(HttpMethod.Post, "rpc/clean_spot", new JsonObject { ["p_spot"] = spot }.ToJsonString());
        if (!ok) return (null, Friendly(text));
        return int.TryParse(text.Trim(), out int points) ? (points, null) : (null, null);
    }

    /// <summary>Envoie la disposition des meubles. Null si c'est bon.</summary>
    public static async Task<string?> SaveHouseAsync(HouseState house)
    {
        var json = new JsonObject { ["p_house"] = JsonSerializer.SerializeToNode(house) };
        var (ok, text) = await CallAsync(HttpMethod.Post, "rpc/save_house", json.ToJsonString());
        return ok ? null : Friendly(text);
    }

    // =====================================================================
    //  Applis de travail communes + menu dev
    // =====================================================================

    /// <summary>La liste des applis de travail choisie par le dev (null si injoignable).</summary>
    public static async Task<List<string>?> WorkAppsAsync()
    {
        var (ok, text) = await CallAsync(HttpMethod.Get, "app_settings?key=eq.work_apps&select=value");
        if (!ok) return null;
        try
        {
            var rows = JsonNode.Parse(text) as JsonArray;
            if (rows is not { Count: > 0 } || rows[0]?["value"] is not JsonArray apps) return null;
            var list = new List<string>();
            foreach (var a in apps) if (a?.GetValue<string>() is { Length: > 0 } name) list.Add(name);
            return list.Count > 0 ? list : null;
        }
        catch { return null; }
    }

    /// <summary>Vérifie le code dev auprès du serveur (le code n'est jamais stocké dans le launcher).</summary>
    public static async Task<(bool Ok, string? Error)> DevCheckAsync(string code)
    {
        var (ok, text) = await CallAsync(HttpMethod.Post, "rpc/dev_check", new JsonObject { ["p_code"] = code }.ToJsonString());
        if (!ok) return (false, Friendly(text));
        return text.Trim() == "true" ? (true, null) : (false, "code incorrect (ou trop d'essais : attends 10 minutes)");
    }

    public static async Task<string?> DevSetWorkAppsAsync(string code, List<string> apps)
    {
        var body = new JsonObject { ["p_code"] = code, ["p_apps"] = new JsonArray(apps.Select(a => (JsonNode?)JsonValue.Create(a)).ToArray()) };
        var (ok, text) = await CallAsync(HttpMethod.Post, "rpc/dev_set_work_apps", body.ToJsonString());
        if (!ok) return Friendly(text);
        return text.Trim() == "true" ? null : "code dev refusé";
    }

    // =====================================================================
    //  Cartes à collectionner + bonus code
    // =====================================================================

    /// <summary>Mes cartes : id (c01…c20, g01…g20) → nombre d'exemplaires. Null si injoignable.</summary>
    public static async Task<Dictionary<string, int>?> CardsAsync()
    {
        if (!Ready) return null;
        var (ok, text) = await CallAsync(HttpMethod.Get, "user_cards?select=card,count");
        if (!ok) return null;
        try
        {
            var result = new Dictionary<string, int>();
            foreach (var row in JsonNode.Parse(text) as JsonArray ?? new JsonArray())
                if (row?["card"]?.GetValue<string>() is { } card) result[card] = row["count"]?.GetValue<int>() ?? 0;
            return result;
        }
        catch { return null; }
    }

    /// <summary>Prix d'un booster (réglé sur le serveur, 100 par défaut).</summary>
    public static async Task<int> BoosterPriceAsync()
    {
        var (ok, text) = await CallAsync(HttpMethod.Get, "app_settings?key=eq.booster_price&select=value");
        if (!ok) return 100;
        try { return JsonNode.Parse(text) is JsonArray { Count: > 0 } rows ? rows[0]?["value"]?.GetValue<int>() ?? 100 : 100; }
        catch { return 100; }
    }

    /// <summary>Ouvre un booster (tirage fait par le serveur) : les 3 cartes dans l'ordre, et les points restants.</summary>
    public static async Task<(List<string>? Cards, int Points, string? Error)> OpenBoosterAsync()
    {
        var (ok, text) = await CallAsync(HttpMethod.Post, "rpc/open_booster", "{}");
        if (!ok) return (null, 0, text.Contains("open_booster") ? "le script supabase/class_v4.sql n'a pas encore été lancé dans Supabase" : Friendly(text));
        try
        {
            var node = JsonNode.Parse(text);
            var cards = new List<string>();
            foreach (var c in node?["cards"] as JsonArray ?? new JsonArray())
                if (c?.GetValue<string>() is { } id) cards.Add(id);
            return (cards, node?["points"]?.GetValue<int>() ?? 0, null);
        }
        catch (Exception ex) { return (null, 0, ex.Message); }
    }

    /// <summary>Annonce des lignes de code ajoutées : renvoie les points bonus accordés par le serveur (0 si rien).</summary>
    public static async Task<int> ClaimCodeBonusAsync(int lines)
    {
        if (!Ready) return 0;
        var (ok, text) = await CallAsync(HttpMethod.Post, "rpc/claim_code_bonus", new JsonObject { ["p_lines"] = lines }.ToJsonString());
        return ok && int.TryParse(text.Trim(), out int gain) ? gain : 0;
    }

    // =====================================================================
    //  Un même perso sur plusieurs PC
    // =====================================================================

    /// <summary>Crée un code (8 caractères, 15 min) à taper sur l'autre PC. Renvoie (code, erreur).</summary>
    public static async Task<(string? Code, string? Error)> CreateLinkCodeAsync()
    {
        var (ok, text) = await CallAsync(HttpMethod.Post, "rpc/create_link_code", "{}");
        if (!ok) return (null, Friendly(text));
        return (text.Trim().Trim('"'), null);
    }

    /// <summary>Lie ce PC au perso du code, puis recharge pseudo, classe et perso. Null si c'est bon.</summary>
    public static async Task<string?> UseLinkCodeAsync(string code)
    {
        var (ok, text) = await CallAsync(HttpMethod.Post, "rpc/use_link_code", new JsonObject { ["p_code"] = code.Trim().ToUpperInvariant() }.ToJsonString());
        if (!ok) return Friendly(text);
        string id = text.Trim().Trim('"');
        if (id.Length == 0 || id == "null") return "code faux ou expiré (il dure 15 minutes)";
        Settings.ProfileId = id == Settings.UserId ? "" : id;
        s_profileIdChecked = true;
        var (got, profile) = await CallAsync(HttpMethod.Get, $"profiles?id=eq.{MyId}&select=name,class_code,avatar,discreet");
        if (got)
        {
            try
            {
                if (JsonNode.Parse(profile) is JsonArray { Count: > 0 } rows && rows[0] is JsonObject row)
                {
                    Settings.Name = row["name"]?.GetValue<string>() ?? Settings.Name;
                    Settings.ClassCode = row["class_code"]?.GetValue<string>() ?? Settings.ClassCode;
                    Settings.Discreet = row["discreet"]?.GetValue<bool>() ?? Settings.Discreet;
                    if (row["avatar"] is JsonObject avatar) Settings.Avatar = avatar.Deserialize<AvatarData>() ?? Settings.Avatar;
                    Settings.SetupDone = true;
                }
            }
            catch { }
        }
        SaveNeeded?.Invoke();
        return null;
    }

    /// <summary>Supprime mon perso (sur un PC lié : délie seulement ce PC). Null si c'est bon.</summary>
    public static async Task<string?> DeleteMyProfileAsync()
    {
        var (ok, text) = await CallAsync(HttpMethod.Post, "rpc/delete_my_profile", "{}");
        if (!ok) return Friendly(text);
        Settings.ProfileId = "";
        Settings.SetupDone = false;
        Settings.House = new();
        s_profileIdChecked = false;
        SaveNeeded?.Invoke();
        return null;
    }

    // =====================================================================
    //  Supervision (menu dev) : chaque appel redonne le code dev, vérifié par le serveur
    // =====================================================================

    public static async Task<List<DevProfile>?> DevProfilesAsync(string code)
    {
        var (ok, text) = await CallAsync(HttpMethod.Post, "rpc/dev_profiles", new JsonObject { ["p_code"] = code }.ToJsonString());
        if (!ok) { LastError = text.Contains("dev_profiles") ? "le script supabase/class_v5.sql n'a pas encore été lancé dans Supabase" : Friendly(text); return null; }
        if (text.Trim() == "null") { LastError = "code dev refusé"; return null; }
        try { return JsonSerializer.Deserialize<List<DevProfile>>(text); } catch (Exception ex) { LastError = ex.Message; return null; }
    }

    public static async Task<string?> DevDeleteAsync(string code, string id)
    {
        var (ok, text) = await CallAsync(HttpMethod.Post, "rpc/dev_delete_profile", new JsonObject { ["p_code"] = code, ["p_id"] = id }.ToJsonString());
        if (!ok) return Friendly(text);
        return text.Trim() == "true" ? null : "refusé (code dev ou perso introuvable)";
    }

    public static async Task<(int? Points, string? Error)> DevAddPointsAsync(string code, string id, int delta)
    {
        var (ok, text) = await CallAsync(HttpMethod.Post, "rpc/dev_add_points", new JsonObject { ["p_code"] = code, ["p_id"] = id, ["p_delta"] = delta }.ToJsonString());
        if (!ok) return (null, Friendly(text));
        return int.TryParse(text.Trim(), out int points) ? (points, null) : (null, "refusé (code dev ou perso introuvable)");
    }

    public static async Task<string?> DevUpdateAsync(string code, string id, string? name, string? classCode)
    {
        var body = new JsonObject { ["p_code"] = code, ["p_id"] = id, ["p_name"] = name, ["p_class"] = classCode };
        var (ok, text) = await CallAsync(HttpMethod.Post, "rpc/dev_update_profile", body.ToJsonString());
        if (!ok) return Friendly(text);
        return text.Trim() == "true" ? null : "refusé (code dev ou perso introuvable)";
    }

    /// <summary>Message serveur → phrase lisible.</summary>
    private static string Friendly(string text) =>
        text.Contains("pas assez") ? "pas assez de points"
        : text.Contains("link_code") || text.Contains("delete_my_profile") ? "le script supabase/class_v3.sql n'a pas encore été lancé dans Supabase"
        : text.Contains("Could not find the function") || text.Contains("does not exist") ? "le script supabase/class_v2.sql n'a pas encore été lancé dans Supabase"
        : text;

    /// <summary>Achète un objet : renvoie les points restants, ou un message d'erreur.</summary>
    public static async Task<(int? Points, string? Error)> BuyAsync(string item)
    {
        var (ok, text) = await CallAsync(HttpMethod.Post, "rpc/buy_item", new JsonObject { ["p_item"] = item }.ToJsonString());
        if (!ok) return (null, Friendly(text));
        return int.TryParse(text.Trim(), out int points) ? (points, null) : (null, null);
    }
}
