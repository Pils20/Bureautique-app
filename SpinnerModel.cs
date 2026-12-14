using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace BureautiqueApp;

/// <summary>Type d'un réglage du hand spinner.</summary>
public enum SpinnerParamKind { Number, Color, Choice, Toggle }

/// <summary>Un réglage du hand spinner (le menu de réglages est fabriqué automatiquement à partir de cette liste).</summary>
public sealed record SpinnerParam(string Piece, string Key, string Label, SpinnerParamKind Kind, string Default,
                                  double Min = 0, double Max = 100, string[]? Choices = null, string Unit = "")
{
    public string Id => Piece + "." + Key;
}

/// <summary>
/// Les 4 pièces du hand spinner, 10 réglages chacune.
/// Les valeurs sont gardées en texte (dans la config) et lues avec les petites fonctions en bas.
/// </summary>
public static class SpinnerModel
{
    public static readonly (string Key, string Name)[] Pieces =
    {
        ("body", "Corps"), ("center", "Roulement central"), ("weights", "Roulements des bras"), ("physics", "Rotation"),
    };

    private static SpinnerParam N(string piece, string key, string label, double def, double min, double max, string unit = "") =>
        new(piece, key, label, SpinnerParamKind.Number, def.ToString(CultureInfo.InvariantCulture), min, max, Unit: unit);
    private static SpinnerParam Col(string piece, string key, string label, string def) => new(piece, key, label, SpinnerParamKind.Color, def);
    private static SpinnerParam Ch(string piece, string key, string label, string def, params string[] choices) =>
        new(piece, key, label, SpinnerParamKind.Choice, def, Choices: choices);
    private static SpinnerParam T(string piece, string key, string label, bool def) =>
        new(piece, key, label, SpinnerParamKind.Toggle, def ? "1" : "0");

    /// <summary>Version des réglages : si elle change, les anciens réglages sont oubliés.</summary>
    public const string Version = "3d-1";

    public static readonly SpinnerParam[] All =
    {
        // ----- Corps (par défaut : noir brillant, comme un vrai) -----
        N("body", "arms", "Nombre de bras", 3, 2, 8),
        N("body", "length", "Longueur des bras", 92, 60, 140, "mm"),
        N("body", "width", "Largeur des bras", 40, 20, 80, "mm"),
        N("body", "waist", "Bras « taille de guêpe »", 30, 0, 80, "%"),
        N("body", "thickness", "Épaisseur", 9, 4, 20, "mm"),
        Ch("body", "tipShape", "Forme autour des roulements", "Rond", "Rond", "Hexagone", "Étoile", "Carré arrondi", "Engrenage"),
        Col("body", "color1", "Couleur", "#0B0B0D"),
        Col("body", "color2", "Couleur 2 (reflets / dégradé)", "#2A2A30"),
        Ch("body", "finish", "Finition", "Brillant", "Mat", "Brillant", "Métal", "Carbone", "Holographique"),
        N("body", "bevel", "Arrondi des bords", 2.5, 0, 5, "mm"),

        // ----- Roulement central + capuchon -----
        N("center", "size", "Taille du roulement", 44, 30, 70, "mm"),
        Ch("center", "capShape", "Forme du capuchon", "Dôme", "Dôme", "Plat", "Bouton creux"),
        Col("center", "cap1", "Couleur du capuchon", "#E9ECF0"),
        Col("center", "cap2", "Couleur 2 du capuchon", "#8E959E"),
        Col("center", "race", "Couleur de la bague", "#D5D9DF"),
        N("center", "balls", "Billes visibles", 7, 0, 12),
        Ch("center", "logo", "Motif sur le capuchon", "Aucun", "Aucun", "B", "Étoile", "Éclair", "Cercle", "Spirale"),
        Col("center", "logoColor", "Couleur du motif", "#16161A"),
        N("center", "shine", "Brillance du métal", 85, 0, 100, "%"),
        N("center", "capHeight", "Hauteur du capuchon", 50, 0, 100, "%"),

        // ----- Roulements au bout des bras -----
        N("weights", "size", "Taille des roulements", 44, 30, 64, "mm"),
        Ch("weights", "type", "Type de roulement", "Ouvert (billes visibles)", "Ouvert (billes visibles)", "Flasque métal", "Flasque noire", "Céramique"),
        Col("weights", "race", "Couleur des bagues", "#D5D9DF"),
        Col("weights", "ballColor", "Couleur des billes", "#C7CCD4"),
        N("weights", "balls", "Nombre de billes", 7, 5, 12),
        Col("weights", "shield", "Couleur du flasque", "#1E2329"),
        N("weights", "mass", "Masse (inertie)", 6, 1, 10),
        T("weights", "led", "LED lumineuses", false),
        Col("weights", "ledColor", "Couleur des LED", "#22D3EE"),
        N("weights", "shine", "Brillance du métal", 85, 0, 100, "%"),

        // ----- Rotation -----
        N("physics", "friction", "Frottement", 20, 1, 100, "%"),
        N("physics", "power", "Force du lancer", 100, 10, 250, "%"),
        N("physics", "maxRpm", "Vitesse max", 3000, 300, 6000, "tr/min"),
        N("physics", "blur", "Flou de vitesse", 60, 0, 100, "%"),
        T("physics", "trail", "Traînée lumineuse", false),
        Ch("physics", "sound", "Son", "Clics", "Clics", "Doux", "Silence"),
        Ch("physics", "direction", "Sens autorisé", "Les deux", "Les deux", "Horaire", "Anti-horaire"),
        N("physics", "wobble", "Vibration à haute vitesse", 20, 0, 100, "%"),
        T("physics", "strobe", "Effet stroboscope", false),
        N("physics", "tilt", "Inclinaison de la vue", 30, 0, 60, "°"),
    };

    public static SpinnerParam Get(string id) => All.First(p => p.Id == id);

    // ---------- Lecture des valeurs ----------

    public static string Raw(IReadOnlyDictionary<string, string> values, string id) =>
        values.TryGetValue(id, out var v) ? v : Get(id).Default;

    public static double Num(IReadOnlyDictionary<string, string> values, string id)
    {
        var p = Get(id);
        return double.TryParse(Raw(values, id).Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var d)
            ? Math.Clamp(d, p.Min, p.Max)
            : double.Parse(p.Default, CultureInfo.InvariantCulture);
    }

    public static bool On(IReadOnlyDictionary<string, string> values, string id) => Raw(values, id) == "1";

    /// <summary>Valeurs au hasard (pour le bouton « Aléatoire »), sauf la physique.</summary>
    public static void Randomize(IDictionary<string, string> values, Random random)
    {
        foreach (var p in All.Where(p => p.Piece != "physics"))
        {
            values[p.Id] = p.Kind switch
            {
                SpinnerParamKind.Number => Math.Round(p.Min + random.NextDouble() * (p.Max - p.Min)).ToString(CultureInfo.InvariantCulture),
                SpinnerParamKind.Color => $"#{random.Next(0x1000000):X6}",
                SpinnerParamKind.Choice => p.Choices![random.Next(p.Choices.Length)],
                _ => random.Next(2).ToString()
            };
        }
    }
}
