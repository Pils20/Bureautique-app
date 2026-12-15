using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace BureautiqueApp;

/// <summary>
/// « Private Client » : un faux menu de triche, pour rire. AUCUNE fonction ne fait quoi que ce soit :
/// rien ne lit ni ne touche un jeu. Ce sont juste des réglages enregistrés et un aperçu dessiné
/// sur un mannequin d'entraînement inventé (PrivatePreview).
/// </summary>
public static class PrivateClient
{
    // Empreinte SHA-256 du mot de passe : le mot de passe lui-même n'est pas écrit en clair dans le code.
    // (C'est un cadenas pour rire : quelqu'un qui lit le code peut toujours le contourner.)
    private const string PasswordHash = "09cc4e8949f879b765e049486725c2afe7f554ea98a753af222c0ca5593bcc83";

    public static bool CheckPassword(string password)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(password))).ToLowerInvariant();
        return hash == PasswordHash;
    }

    /// <summary>Déverrouillé jusqu'à la fermeture de l'appli.</summary>
    public static bool Unlocked { get; set; }

    private static readonly string[] Keys = { "Clic droit", "Clic gauche", "Souris 4", "Souris 5", "Maj", "Alt", "Ctrl", "Espace", "Inser", "E", "F", "V", "X" };

    public static readonly PcTab[] Tabs =
    {
        new("aim", "Aim", "", new[]
        {
            new PcGroup("Aimbot", new[]
            {
                PcItem.Toggle("aim.on", "Activé", true),
                PcItem.KeyBind("aim.key", "Touche", "Souris 4"),
                PcItem.Slider("aim.fov", "Champ (FOV)", 1, 180, 12, "°"),
                PcItem.Slider("aim.smooth", "Lissage", 1, 100, 45, ""),
                PcItem.Choice("aim.bone", "Cible", new[] { "Tête", "Cou", "Torse", "Le plus proche" }, "Tête"),
                PcItem.Toggle("aim.vis", "Seulement si visible", true),
                PcItem.Toggle("aim.team", "Ignorer les coéquipiers", true),
            }),
            new PcGroup("Contrôle du recul", new[]
            {
                PcItem.Toggle("rcs.on", "Activé", false),
                PcItem.Slider("rcs.x", "Force horizontale", 0, 100, 60, "%"),
                PcItem.Slider("rcs.y", "Force verticale", 0, 100, 80, "%"),
                PcItem.Slider("rcs.start", "Après la balle n°", 1, 10, 2, ""),
            }),
            new PcGroup("Triggerbot", new[]
            {
                PcItem.Toggle("trig.on", "Activé", false),
                PcItem.KeyBind("trig.key", "Touche", "Alt"),
                PcItem.Slider("trig.delay", "Délai", 0, 300, 40, " ms"),
                PcItem.Choice("trig.mode", "Mode", new[] { "Maintenir", "Basculer", "Toujours" }, "Maintenir"),
            }, Right: true),
            new PcGroup("Affichage", new[]
            {
                PcItem.Toggle("aim.circle", "Cercle du FOV", true, "aim.circle.c", "#E5484D"),
                PcItem.Toggle("aim.target", "Marquer la cible", true, "aim.target.c", "#FACC15"),
                PcItem.Slider("aim.circle.w", "Épaisseur du cercle", 1, 5, 1, " px"),
            }, Right: true),
        }),

        new("esp", "ESP", "", new[]
        {
            new PcGroup("Affichage des joueurs", new[]
            {
                PcItem.Toggle("esp.on", "Activé", true),
                PcItem.Slider("esp.dist", "Distance max", 10, 500, 150, " m"),
                PcItem.Toggle("esp.box", "Boîte", true, "esp.box.c", "#E5484D", "esp.box.h", "#8B5CF6"),
                PcItem.Choice("esp.box.style", "Style de boîte", new[] { "2D", "Coins", "3D" }, "Coins"),
                PcItem.Toggle("esp.skel", "Squelette", true, "esp.skel.c", "#F4F4F8", "esp.skel.h", "#22D3EE"),
                PcItem.Toggle("esp.head", "Point sur la tête", false, "esp.head.c", "#FACC15"),
                PcItem.Toggle("esp.health", "Barre de vie", true),
                PcItem.Choice("esp.health.pos", "Position de la vie", new[] { "Gauche", "Droite", "Dessous" }, "Gauche"),
                PcItem.Toggle("esp.name", "Nom", true),
                PcItem.Toggle("esp.distance", "Distance", true),
                PcItem.Toggle("esp.snap", "Lignes de visée", false, "esp.snap.c", "#E5484D"),
            }),
            new PcGroup("Infos arme", new[]
            {
                PcItem.Toggle("esp.weapon", "Nom de l'arme", true),
                PcItem.Toggle("esp.ammo", "Munitions", true),
                PcItem.Toggle("esp.flags", "Badges (rechargement, visé…)", false),
            }, Right: true),
            new PcGroup("Chams", new[]
            {
                PcItem.Toggle("cham.on", "Activé", true),
                PcItem.Toggle("cham.vis", "Visible", true, "cham.vis.c", "#C084FC"),
                PcItem.Toggle("cham.hid", "Derrière les murs", true, "cham.hid.c", "#60A5FA"),
                PcItem.Choice("cham.style", "Matière", new[] { "Plate", "Brillante", "Fil de fer" }, "Brillante"),
                PcItem.Slider("cham.alpha", "Opacité", 10, 100, 70, "%"),
            }, Right: true),
            new PcGroup("Lueur", new[]
            {
                PcItem.Toggle("glow.on", "Contour lumineux", false, "glow.c", "#E5484D"),
                PcItem.Slider("glow.size", "Taille", 1, 20, 8, " px"),
            }, Right: true),
        }, Preview: true),

        new("world", "World", "", new[]
        {
            new PcGroup("Objets", new[]
            {
                PcItem.Toggle("world.weapons", "Armes au sol", true, "world.weapons.c", "#F4F4F8"),
                PcItem.Toggle("world.nades", "Grenades", true, "world.nades.c", "#FB923C"),
                PcItem.Toggle("world.bomb", "Bombe et minuteur", true, "world.bomb.c", "#EF4444"),
                PcItem.Slider("world.dist", "Distance max", 10, 300, 80, " m"),
            }),
            new PcGroup("Ambiance", new[]
            {
                PcItem.Toggle("world.sky", "Couleur du ciel", false, "world.sky.c", "#7C3AED"),
                PcItem.Slider("world.bright", "Luminosité", 0, 200, 100, "%"),
                PcItem.Toggle("world.night", "Mode nuit", false),
                PcItem.Slider("world.fov", "FOV de la caméra", 60, 130, 90, "°"),
            }),
            new PcGroup("Radar", new[]
            {
                PcItem.Toggle("radar.on", "Radar 2D", true),
                PcItem.Slider("radar.zoom", "Zoom", 1, 10, 4, "x"),
                PcItem.Slider("radar.size", "Taille", 120, 400, 220, " px"),
            }, Right: true),
            new PcGroup("Grenades", new[]
            {
                PcItem.Toggle("nade.traj", "Trajectoire", true, "nade.traj.c", "#22D3EE"),
                PcItem.Toggle("nade.timer", "Minuteur de fumée", true),
            }, Right: true),
        }),

        new("misc", "Misc", "", new[]
        {
            new PcGroup("Mouvement", new[]
            {
                PcItem.Toggle("mv.bhop", "Saut automatique", false),
                PcItem.Toggle("mv.strafe", "Strafe automatique", false),
                PcItem.KeyBind("mv.key", "Touche", "Espace"),
            }),
            new PcGroup("Divers", new[]
            {
                PcItem.Toggle("misc.spec", "Liste des spectateurs", true),
                PcItem.Toggle("misc.hit", "Hitmarker", true, "misc.hit.c", "#F4F4F8"),
                PcItem.Choice("misc.hitsound", "Son du hitmarker", new[] { "Aucun", "Clic", "Cloche", "Bulle" }, "Clic"),
                PcItem.Toggle("misc.watermark", "Filigrane", true),
            }, Right: true),
            new PcGroup("Menu", new[]
            {
                PcItem.Toggle("menu.anim", "Animations", true),
                PcItem.KeyBind("menu.key", "Ouvrir le menu", "Inser"),
                PcItem.Slider("menu.dpi", "Taille du menu", 80, 150, 100, "%"),
            }, Right: true),
        }),

        new("config", "Config", "", new[]
        {
            new PcGroup("Profils", new[]
            {
                PcItem.Choice("cfg.profile", "Profil", new[] { "Legit", "Semi-rage", "Rage", "Perso" }, "Legit"),
                PcItem.Toggle("cfg.autoload", "Charger au démarrage", true),
                PcItem.Toggle("cfg.stream", "Mode stream (cache le menu)", false),
            }),
            new PcGroup("Réinitialiser", new[]
            {
                PcItem.Button("cfg.reset", "Remettre tous les réglages par défaut"),
            }, Right: true),
        }),
    };

    public static IEnumerable<PcItem> AllItems => Tabs.SelectMany(t => t.Groups).SelectMany(g => g.Items);

    public static string KeyName(string current, int step)
    {
        int i = Array.IndexOf(Keys, current);
        return Keys[((i < 0 ? 0 : i) + step + Keys.Length) % Keys.Length];
    }

    // ----- Valeurs enregistrées (AppConfig.PrivateClient) -----

    public static Dictionary<string, string> Values { get; set; } = new();

    private static readonly Dictionary<string, string> Defaults = BuildDefaults();

    private static Dictionary<string, string> BuildDefaults()
    {
        var d = new Dictionary<string, string>();
        foreach (var item in AllItems)
        {
            if (item.Key.Length > 0) d[item.Key] = item.Default;
            if (item.ColorKey != null) d[item.ColorKey] = item.ColorDefault!;
            if (item.ColorKey2 != null) d[item.ColorKey2] = item.Color2Default!;
        }
        return d;
    }

    public static string Get(string key) =>
        Values.TryGetValue(key, out var v) ? v : Defaults.TryGetValue(key, out var d) ? d : "";

    public static bool On(string key) => Get(key) == "1";

    public static double Num(string key) =>
        double.TryParse(Get(key), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;

    public static void Set(string key, string value) => Values[key] = value;

    public static void Reset() => Values.Clear();
}

public enum PcKind { Toggle, Slider, Choice, Key, Button }

public sealed record PcItem(PcKind Kind, string Key, string Label, string Default)
{
    public double Min { get; init; }
    public double Max { get; init; }
    public string Unit { get; init; } = "";
    public string[] Options { get; init; } = Array.Empty<string>();
    public string? ColorKey { get; init; }      // pastille de couleur « visible »
    public string? ColorDefault { get; init; }
    public string? ColorKey2 { get; init; }     // 2e pastille « caché » (derrière les murs)
    public string? Color2Default { get; init; }

    public static PcItem Toggle(string key, string label, bool on, string? colorKey = null, string? color = null,
                                string? colorKey2 = null, string? color2 = null) =>
        new(PcKind.Toggle, key, label, on ? "1" : "0")
        {
            ColorKey = colorKey, ColorDefault = color, ColorKey2 = colorKey2, Color2Default = color2,
        };

    public static PcItem Slider(string key, string label, double min, double max, double value, string unit) =>
        new(PcKind.Slider, key, label, value.ToString(System.Globalization.CultureInfo.InvariantCulture)) { Min = min, Max = max, Unit = unit };

    public static PcItem Choice(string key, string label, string[] options, string value) =>
        new(PcKind.Choice, key, label, value) { Options = options };

    public static PcItem KeyBind(string key, string label, string value) => new(PcKind.Key, key, label, value);

    public static PcItem Button(string key, string label) => new(PcKind.Button, key, label, "");
}

public sealed record PcGroup(string Title, PcItem[] Items, bool Right = false);

public sealed record PcTab(string Key, string Title, string Icon, PcGroup[] Groups, bool Preview = false);
