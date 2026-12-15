using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BureautiqueApp;

public enum WidgetMode
{
    Desktop,   // collé au bureau, derrière les fenêtres
    Normal,    // fenêtre normale
    TopMost    // toujours au premier plan
}

public enum WidgetStyle
{
    Card,      // carte arrondie façon Apple
    Frameless  // juste le GIF (pour les GIF détourés)
}

public enum WidgetKind
{
    Gif,
    Clock,
    Weather,
    Note,
    Countdown,
    Music,
    Cube,
    Spinner,
    Drawing,
    Deadlines
}

public class WidgetConfig
{
    public WidgetKind Kind { get; set; } = WidgetKind.Gif;
    public string Text { get; set; } = "";          // post-it, titre du compte à rebours
    public string City { get; set; } = "";          // météo
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public DateTime? Target { get; set; }           // compte à rebours

    public string ImagePath { get; set; } = "";
    public int X { get; set; }
    public int Y { get; set; }
    public double Scale { get; set; } = 1.0;
    public double Opacity { get; set; } = 1.0;
    public WidgetMode Mode { get; set; } = WidgetMode.Desktop;
    public bool Locked { get; set; }
    public WidgetStyle Style { get; set; } = WidgetStyle.Card;
}

public class ColorSettings
{
    public int Saturation { get; set; } = 100;  // 0 .. 200 (AMD, 100 = neutre)
    public int Brightness { get; set; } = 0;    // -50 .. +50
    public int Contrast { get; set; } = 100;    // 50 .. 150 (%)
    public int Gamma { get; set; } = 100;       // 50 .. 250 (1.00 = neutre)
    public int Red { get; set; } = 100;         // 0 .. 100 (%)
    public int Green { get; set; } = 100;
    public int Blue { get; set; } = 100;

    [JsonIgnore]
    public bool IsDefault => Saturation == 100 && Brightness == 0 && Contrast == 100 && Gamma == 100
                             && Red == 100 && Green == 100 && Blue == 100;

    public ColorSettings Clone() => (ColorSettings)MemberwiseClone();

    public bool SameAs(ColorSettings o) =>
        Saturation == o.Saturation && Brightness == o.Brightness && Contrast == o.Contrast
        && Gamma == o.Gamma && Red == o.Red && Green == o.Green && Blue == o.Blue;
}

/// <summary>Réglages sauvegardés dans %AppData%\BureautiqueApp\config.json</summary>
/// <summary>Réglages de l'overlay FPS / performances visible en jeu.</summary>
public class OverlaySettings
{
    public bool Enabled { get; set; }
    public bool Locked { get; set; }
    public int X { get; set; } = 24;
    public int Y { get; set; } = 24;
    public double Scale { get; set; } = 1.0;
    public double Opacity { get; set; } = 0.9;
    public bool ShowFps { get; set; } = true;
    public bool ShowLow { get; set; } = true;
    public bool ShowFrameTime { get; set; }
    public bool ShowGpu { get; set; } = true;
    public bool ShowCpu { get; set; } = true;
    public bool ShowVram { get; set; } = true;
    public bool ShowGpuTemp { get; set; }
    public bool ShowGame { get; set; } = true;
    public bool ShowCpuTemp { get; set; } = true;
    public bool ShowPing { get; set; } = true;     // latence vers Internet (ms)
    public bool ShowJitter { get; set; }           // gigue (ms)
    public bool ShowLoss { get; set; }             // paquets perdus (%)
    public bool ShowWifi { get; set; }             // signal Wi-Fi (%)
    public bool HideInValorant { get; set; }
    public bool Horizontal { get; set; }
}

public class AppConfig
{
    public List<WidgetConfig> Widgets { get; set; } = new();
    public Dictionary<string, ColorSettings> Colors { get; set; } = new();
    public bool ReapplyColorsAtStartup { get; set; } = true;
    public CrosshairSettings Crosshair { get; set; } = new();
    public AppearanceSettings Appearance { get; set; } = new();
    public bool FidgetSounds { get; set; } = true;
    public string PsuName { get; set; } = "";
    public List<AimResult> AimHistory { get; set; } = new();     // 10 derniers scores, le plus récent en premier
    public AimMode AimMode { get; set; } = AimMode.Gridshot;
    public AimDifficulty AimDifficulty { get; set; } = AimDifficulty.Normal;
    public int AimSeconds { get; set; } = 30;
    public bool AimFullscreen { get; set; }

    // Classement en ligne de l'Aim trainer : pseudo, identifiant (aléatoire, propre à ce PC), meilleur score envoyé par classement.
    public string AimPlayerName { get; set; } = "";
    public Guid AimPlayerId { get; set; }
    public Dictionary<string, double> AimOnlineBest { get; set; } = new();

    // Bonus
    public string BonusTab { get; set; } = "cube";
    public Dictionary<string, string> SpinnerValues { get; set; } = new();

    // HWiNFO (température du Ryzen)
    public string HwInfoPath { get; set; } = "";
    public bool HwInfoAutoStart { get; set; }
    public OverlaySettings Overlay { get; set; } = new();

    // IA locale (LM Studio + Claude Code)
    public global::BureautiqueApp.LocalAi.LocalAiSettings LocalAi { get; set; } = new();

    // Rendus ISART
    public List<Deadline> Deadlines { get; set; } = new();
    public bool DeadlinesSeeded { get; set; }
    public string DeadlinesScanFolder { get; set; } = "";

    // Catégories du menu masquées (Paramètres → Catégories)
    public List<string> HiddenCategories { get; set; } = new();

    // Nouvelle interface noir et rouge déjà appliquée (l'ancien violet par défaut passe au rouge une seule fois)
    public bool UiRedesignDone { get; set; }

    // IA Image Gen : FaceFusion officiel (dossier, modèle d'échange choisi, liste lue dans FaceFusion)
    public string FaceFusionDir { get; set; } = "";
    public string FaceFusionModel { get; set; } = "";
    public List<string> FaceFusionModels { get; set; } = new();

    // IA Image Gen : ComfyUI officiel (dossier de la version portable)
    public string ComfyDir { get; set; } = "";

    // Outils : historique du presse-papiers (désactivé par défaut), textes épinglés, notes et tâches
    public bool ClipboardHistoryOn { get; set; }
    public List<string> ClipPins { get; set; } = new();
    public string Notes { get; set; } = "";
    public List<TodoItem> Todos { get; set; } = new();

    // Jeux : profils par jeu, jeux ajoutés à la main, temps de jeu compté par le launcher (secondes par processus)
    public List<PcTools.GameProfile> GameProfiles { get; set; } = new();
    public List<PcTools.CustomGame> CustomGames { get; set; } = new();

    // Mode Big Picture : ouverture au démarrage, éléments ajoutés à la main, catégories choisies, favoris, récents
    public PcTools.BigPictureSettings BigPicture { get; set; } = new();

    /// <summary>PC portable à deux cartes graphiques : la préférence « carte puissante » a déjà été posée une fois.</summary>
    public bool GpuPreferenceSet { get; set; }
    public bool GpuPreferenceFixed { get; set; }   // ancien forçage NVIDIA annulé (gels sur PC portable)

    /// <summary>« Ma classe » : pseudo, code de classe, perso, compte anonyme, applis de travail.</summary>
    public PcTools.ClassSettings Class { get; set; } = new();
    public Dictionary<string, long> PlayTime { get; set; } = new();

    // Réglages d'avant un profil de jeu, gardés sur le disque pendant le jeu :
    // si l'appli plante (ou le PC s'éteint) en pleine partie, tout est remis au prochain lancement.
    public ProfileRestore? PendingProfileRestore { get; set; }

    // Optimisation PC : plan d'alimentation automatique en jeu
    public bool PowerGameAuto { get; set; }
    public string PowerGamePlan { get; set; } = "";

    // Autoclicker souris + clavier (catégorie FREE)
    public AutoClickSettings AutoClick { get; set; } = new();

    // Réglages du faux menu « Private Client » (clé → valeur)
    public Dictionary<string, string> PrivateClient { get; set; } = new();

    // Mode de l'appli : performance | balanced | ultra (voir AppModes)
    public string PerfMode { get; set; } = "ultra";

    // Météo de l'accueil ("" = pas encore choisie)
    public string HomeWeatherCity { get; set; } = "";
    public double HomeWeatherLat { get; set; }
    public double HomeWeatherLon { get; set; }

    // Assistant du premier lancement
    public bool FirstRunDone { get; set; }
    public string StartMonitor { get; set; } = "";   // écran où s'ouvre le launcher ("" = principal)

    // Live Nature : dernière station / caméra regardées
    public string LiveResort { get; set; } = "Isola 2000";
    public string LiveCam { get; set; } = "";

    // IA Image Gen : outils déposés + dernière adresse
    public List<LocalTool> ImageTools { get; set; } = new();
    public string ImageGenUrl { get; set; } = "http://127.0.0.1:7860";

    /// <summary>Raccourcis clavier. Par défaut : crosshair (Ctrl+Maj+X) et valider l'affichage (Ctrl+Maj+Entrée).</summary>
    public List<HotkeyBinding> Hotkeys { get; set; } = new()
    {
        new HotkeyBinding { Action = HotkeyAction.ToggleCrosshair, Modifiers = 2 | 4, Key = 0x58 },
        new HotkeyBinding { Action = HotkeyAction.ConfirmDisplay, Modifiers = 2 | 4, Key = 0x0D },
    };

    public static string Folder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BureautiqueApp");

    private static string FilePath => Path.Combine(Folder, "config.json");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>Vrai si aucun fichier de réglages n'existait : c'est le tout premier lancement sur ce PC.</summary>
    public static bool IsBrandNew { get; private set; }

    public static AppConfig Load()
    {
        IsBrandNew = !File.Exists(FilePath) && !File.Exists(BackupPath);
        var config = TryRead(FilePath);
        if (config == null && File.Exists(FilePath))
        {
            // Fichier abîmé (coupure de courant pendant l'écriture…) : on le met de côté et on reprend la sauvegarde.
            try { File.Copy(FilePath, Path.Combine(Folder, $"config.abime-{DateTime.Now:yyyyMMdd-HHmmss}.json"), true); } catch { }
            config = TryRead(BackupPath);
            RestoredFromBackup = config != null;
        }
        else if (config == null)
        {
            config = TryRead(BackupPath);
            RestoredFromBackup = config != null;
        }
        return config ?? new AppConfig();
    }

    /// <summary>Vrai si config.json était abîmé et que les réglages ont été repris de config.bak.</summary>
    public static bool RestoredFromBackup { get; private set; }

    private static string BackupPath => Path.Combine(Folder, "config.bak");

    private static AppConfig? TryRead(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(path), Options) : null;
        }
        catch
        {
            return null;
        }
    }

    private static readonly object SaveLock = new();

    /// <summary>
    /// Sauvegarde sans risque : on écrit dans config.tmp, puis on remplace config.json d'un seul coup
    /// en gardant l'ancien en config.bak. Une coupure pendant l'écriture ne peut plus tout effacer.
    /// </summary>
    public void Save()
    {
        lock (SaveLock)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                string tmp = Path.Combine(Folder, "config.tmp");
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(fs, this, Options);
                    fs.Flush(true); // vraiment écrit sur le disque avant de remplacer
                }
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, BackupPath, true);
                else File.Move(tmp, FilePath);
            }
            catch (Exception ex)
            {
                CrashGuard.Log("Sauvegarde des réglages", ex);
            }
        }
    }

    public ColorSettings GetColors(string device)
    {
        if (!Colors.TryGetValue(device, out var settings))
        {
            settings = new ColorSettings();
            Colors[device] = settings;
        }
        return settings;
    }
}

/// <summary>Une tâche (Outils → Notes et tâches).</summary>
public class TodoItem
{
    public string Text { get; set; } = "";
    public bool Done { get; set; }
    public DateTime? Due { get; set; }
}

/// <summary>Ce qu'il faut remettre en sortant d'un profil de jeu (null = rien à remettre pour ce réglage).</summary>
public class ProfileRestore
{
    public CrosshairStyle? Crosshair { get; set; }
    public string? ModeDevice { get; set; }
    public int ModeWidth { get; set; }
    public int ModeHeight { get; set; }
    public int ModeHz { get; set; }
    public string? ColorsDevice { get; set; }
    public ColorSettings? Colors { get; set; }
    public string? PowerPlan { get; set; }
}
