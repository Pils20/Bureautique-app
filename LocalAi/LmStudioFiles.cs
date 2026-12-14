using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace BureautiqueApp.LocalAi;

/// <summary>Dossiers de LM Studio sur le disque : modèles et journaux du serveur.</summary>
public static class LmStudioFiles
{
    public static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".lmstudio");

    /// <summary>Dossier des modèles : celui réglé dans LM Studio s'il est trouvé, sinon .lmstudio\models.</summary>
    public static string ModelsFolder
    {
        get
        {
            try
            {
                string settings = Path.Combine(Root, "settings.json");
                if (File.Exists(settings))
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(settings));
                    foreach (var key in new[] { "downloadsFolder", "modelsFolder", "modelsDirectory" })
                        if (doc.RootElement.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String &&
                            Directory.Exists(v.GetString()))
                            return v.GetString()!;
                }
            }
            catch
            {
            }
            return Path.Combine(Root, "models");
        }
    }

    /// <summary>
    /// Ce qu'il faut supprimer pour un modèle (son dossier « éditeur\modèle »), ou null si on n'est pas sûr
    /// que c'est bien un dossier de modèle (on ne supprime jamais au hasard).
    /// </summary>
    public static string? ModelFolderFor(string relativeOrKey)
    {
        string root = Path.GetFullPath(ModelsFolder);
        if (!Directory.Exists(root)) return null;
        string rel = relativeOrKey.Replace('/', Path.DirectorySeparatorChar);
        string full = Path.GetFullPath(Path.Combine(root, rel));
        if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return null;

        // Chemin d'un fichier .gguf → son dossier ; sinon on cherche un dossier de 2 niveaux (éditeur\modèle).
        string? folder = File.Exists(full) ? Path.GetDirectoryName(full) : Directory.Exists(full) ? full : null;
        if (folder == null)
        {
            string name = rel.Split(Path.DirectorySeparatorChar).Last();
            folder = Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories)
                .FirstOrDefault(d => Path.GetFileName(d).Equals(name, StringComparison.OrdinalIgnoreCase) ||
                                     Path.GetFileName(d).Equals(name + "-GGUF", StringComparison.OrdinalIgnoreCase));
        }
        if (folder == null) return null;
        string relFolder = Path.GetRelativePath(root, folder);
        int depth = relFolder.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries).Length;
        return depth == 2 ? folder : null; // éditeur\modèle seulement
    }

    /// <summary>Taille de modèle conseillée pour ce PC : VRAM + une partie de la RAM, moins Windows et le contexte.</summary>
    public static (double MaxGb, string Text) Recommendation(double vramGb, double ramGb)
    {
        double max = Math.Max(2, vramGb + ramGb * 0.65 - 8);
        string kind = max >= 60 ? "jusqu'aux gros modèles MoE (≈ 70-120B en Q4) pour discuter ; pour Claude Code, un 30-35B A3B en Q4 reste le meilleur compromis vitesse / qualité"
                    : max >= 30 ? "un modèle MoE type 30-35B A3B en Q4_K_M (le meilleur choix pour Claude Code sur ce PC)"
                    : max >= 14 ? "un modèle de 7 à 14B en Q4_K_M, ou un petit MoE"
                    : "un petit modèle (3-8B) en Q4 : Claude Code sera limité";
        return (max, $"Ce PC : {vramGb:0} Go de VRAM + {ramGb:0} Go de RAM → fichiers jusqu'à ~{max:0} Go. Conseil : {kind}.");
    }
}

/// <summary>
/// Suit le journal du serveur LM Studio (.lmstudio\server-logs) comme le panneau « Server Logs » de l'appli :
/// à chaque appel, renvoie les nouvelles lignes. Lecture partagée : LM Studio continue d'écrire sans gêne.
/// </summary>
public sealed partial class LmLogTail
{
    private string? _file;
    private long _position;
    private readonly StringBuilder _partial = new();

    public string? CurrentFile => _file;

    public static string LogsFolder => Path.Combine(LmStudioFiles.Root, "server-logs");

    public List<string> Poll()
    {
        var lines = new List<string>();
        string? newest = NewestLog();
        if (newest == null) return lines;
        if (newest != _file)
        {
            _file = newest;
            _partial.Clear();
            try
            {
                long len = new FileInfo(newest).Length;
                _position = Math.Max(0, len - 24 * 1024); // au début : les dernières lignes seulement
            }
            catch
            {
                _position = 0;
            }
        }

        try
        {
            using var fs = new FileStream(_file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (fs.Length < _position) _position = 0; // fichier recommencé
            if (fs.Length == _position) return lines;
            fs.Seek(_position, SeekOrigin.Begin);
            int toRead = (int)Math.Min(fs.Length - _position, 512 * 1024);
            var buffer = new byte[toRead];
            int n = fs.Read(buffer, 0, toRead);
            _position += n;
            _partial.Append(Encoding.UTF8.GetString(buffer, 0, n));
        }
        catch
        {
            return lines;
        }

        string text = _partial.ToString();
        int last = text.LastIndexOf('\n');
        if (last < 0) return lines;
        _partial.Clear();
        _partial.Append(text[(last + 1)..]);
        foreach (var l in text[..last].Split('\n'))
        {
            string line = l.TrimEnd('\r');
            if (line.Length > 0) lines.Add(line.Length > 600 ? line[..600] + "…" : line);
        }
        return lines;
    }

    private static string? NewestLog()
    {
        try
        {
            if (!Directory.Exists(LogsFolder)) return null;
            return new DirectoryInfo(LogsFolder)
                .EnumerateFiles("*.log", SearchOption.AllDirectories)
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault()?.FullName;
        }
        catch
        {
            return null;
        }
    }

    [GeneratedRegex(@"(?i)prompt processing progress:?\s*([\d.]+)\s*%")]
    private static partial Regex ProgressRegex();

    [GeneratedRegex(@"(?i)([\d.]+)\s*tok(?:ens)?\s*/\s*s(?:ec)?")]
    private static partial Regex SpeedRegex();

    /// <summary>Progression de lecture du texte (« Prompt processing progress: 45% ») si la ligne en contient une.</summary>
    public static double? Progress(string line)
    {
        var m = ProgressRegex().Match(line);
        return m.Success && double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Float,
                                            System.Globalization.CultureInfo.InvariantCulture, out double v) ? v : null;
    }

    /// <summary>Vitesse annoncée dans la ligne (« 27.4 tok/sec »), sinon null.</summary>
    public static double? Speed(string line)
    {
        var m = SpeedRegex().Match(line);
        return m.Success && double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Float,
                                            System.Globalization.CultureInfo.InvariantCulture, out double v) ? v : null;
    }

    /// <summary>Niveau de la ligne pour la couleur : 2 erreur, 1 avertissement, 0 normal.</summary>
    public static int Level(string line)
    {
        if (line.Contains("[ERROR]", StringComparison.OrdinalIgnoreCase) || line.Contains("error:", StringComparison.OrdinalIgnoreCase)) return 2;
        if (line.Contains("[WARN", StringComparison.OrdinalIgnoreCase)) return 1;
        return 0;
    }
}
