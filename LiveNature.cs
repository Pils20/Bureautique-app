using System.Collections.Generic;

namespace BureautiqueApp;

/// <summary>Une webcam : son nom, son altitude et l'adresse de son lecteur en direct.</summary>
public sealed record LiveCam(string Name, int Altitude, string Url);

/// <summary>Une station et ses webcams des pistes.</summary>
public sealed record SkiResort(string Name, string Region, string OfficialPage, IReadOnlyList<LiveCam> Cams);

/// <summary>
/// Les webcams « Live Nature ». Adresses relevées sur les pages webcams officielles des stations
/// (lecteurs Skaping et Webcam-HD qu'elles utilisent). Si une station change de caméra,
/// « Page officielle » ouvre toujours la liste à jour.
/// </summary>
public static class LiveNatureCatalog
{
    public static readonly IReadOnlyList<SkiResort> Resorts = new List<SkiResort>
    {
        new("Ancelle", "Champsaur · Hautes-Alpes",
            "https://www.champsaur-valgaudemar.com/decouvrir/toutes-les-webcams/webcam-ancelle/",
            new List<LiveCam>
            {
                new("Sommet piste Zénith", 0, "https://app.webcam-hd.com/champsaur-valgaudemar/ancelle-zenith"),
                new("Station-village", 0, "https://app.webcam-hd.com/ancelle/station"),
            }),

        new("Serre Chevalier", "Briançonnais · Hautes-Alpes",
            "https://www.serre-chevalier.com/en/webcams/",
            new List<LiveCam>
            {
                new("Cucumelle", 2505, "https://www.skaping.com/serre-chevalier/cucumelle"),
                new("Prorel", 2404, "https://www.skaping.com/serre-chevalier/prorel"),
                new("Villeneuve · Plateau de Méa", 2251, "https://www.skaping.com/serre-chevalier/mea"),
                new("Monêtier · Bachas", 2176, "https://www.skaping.com/serrechevalier/monetier"),
                new("Col du Lautaret", 2058, "https://www.skaping.com/serrechevalier/coldulautaret"),
                new("Chantemerle · téléphérique", 1350, "https://www.skaping.com/serre-chevalier/saint-chaffrey"),
                new("Briançon", 1326, "https://www.skaping.com/serre-chevalier/briancon"),
            }),

        new("Avoriaz", "Portes du Soleil · Haute-Savoie",
            "https://www.avoriaz.com/en/discover/discover/live-ski-slope-webcams/",
            new List<LiveCam>
            {
                new("Arare", 1930, "https://www.skaping.com/avoriaz/arare"),
                new("Fornet", 2297, "https://www.skaping.com/avoriaz/fornet"),
            }),

        new("Isola 2000", "Mercantour · Alpes-Maritimes",
            "https://www.isola2000.com/",
            new List<LiveCam>
            {
                new("Sistron", 2603, "https://app.webcam-hd.com/isola/sistron"),
                new("Tête Cabane", 2320, "https://app.webcam-hd.com/isola/isola-2000_tete-cabane"),
                new("Chastillon", 1968, "https://app.webcam-hd.com/isola/isola-2000_chastillon"),
                new("Front de neige", 2010, "https://app.webcam-hd.com/isola/front-de-neige"),
                new("Centre station", 2000, "https://app.webcam-hd.com/isola/isola-2000_centre-station"),
            }),

        new("Valberg", "Mercantour · Alpes-Maritimes",
            "https://www.valberg.com/les-activites/sports-dhiver/webcams/",
            new List<LiveCam>
            {
                new("Panoramique centre station", 0, "https://app.webcam-hd.com/valberg/leysin"),
                new("Place centrale · Ancolies", 0, "https://app.webcam-hd.com/valberg/ancolie"),
                new("Place du village", 0, "https://m.webcam-hd.com/valberg/valberg_village"),
                new("Les Launes (nordique)", 0, "https://app.webcam-hd.com/valberg/nordique_des_launes"),
            }),
    };
}
