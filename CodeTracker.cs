using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BureautiqueApp.PcTools;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace BureautiqueApp;

/// <summary>
/// Bonus « lignes de code » de Ma classe : +5 points toutes les 10 lignes de C# ajoutées.
/// - On surveille les fichiers .cs des dossiers choisis (Documents et Bureau par défaut).
/// - À chaque enregistrement, le fichier est relu par le vrai analyseur C# (Roslyn) : s'il y a une erreur de syntaxe,
///   rien ne compte tant qu'elle n'est pas corrigée. Seules les lignes utiles comptent (pas les lignes vides,
///   les commentaires ni les accolades seules), au plus 30 par enregistrement (un gros copier-coller ne rapporte pas).
/// - Ça ne compte que pendant que tu travailles (Visual Studio, Godot… au premier plan).
/// - C'est le serveur qui donne les points : 10 par minute au plus, 100 par jour au plus.
/// La 1re fois qu'un fichier est enregistré après le lancement du launcher, il sert seulement de point de départ.
/// </summary>
public static class CodeTracker
{
    private const int MaxLinesPerSave = 30;

    private static readonly List<FileSystemWatcher> s_watchers = new();
    private static readonly Dictionary<string, int> s_counts = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, DateTime> s_dirty = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object s_lock = new();
    private static DateTime s_nextClaim = DateTime.MinValue;
    private static bool s_busy;

    /// <summary>Lignes validées en attente d'être envoyées au serveur.</summary>
    public static int PendingLines { get; private set; }
    /// <summary>Points bonus gagnés depuis le lancement.</summary>
    public static int SessionBonus { get; private set; }
    /// <summary>Dernier fichier vu, et s'il avait une erreur de syntaxe.</summary>
    public static string LastStatus { get; private set; } = "";
    public static event Action? Changed;

    public static IReadOnlyList<string> Folders
    {
        get
        {
            var chosen = ClassNet.Settings.CodeFolders;
            if (chosen.Count > 0) return chosen.Where(Directory.Exists).ToList();
            return new[] { Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) }
                .Where(d => d.Length > 0 && Directory.Exists(d)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
    }

    /// <summary>(Re)lance la surveillance des dossiers (au démarrage, et quand la liste change).</summary>
    public static void Restart()
    {
        foreach (var w in s_watchers) { w.EnableRaisingEvents = false; w.Dispose(); }
        s_watchers.Clear();
        if (!ClassNet.Settings.CodeBonus) return;
        foreach (var folder in Folders)
        {
            try
            {
                var w = new FileSystemWatcher(folder, "*.cs")
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                    InternalBufferSize = 64 * 1024,
                };
                w.Changed += OnFile;
                w.Created += OnFile;
                w.Renamed += (_, e) => Mark(e.FullPath);   // Visual Studio enregistre via un fichier temporaire renommé
                w.EnableRaisingEvents = true;
                s_watchers.Add(w);
            }
            catch { }
        }
    }

    private static void OnFile(object sender, FileSystemEventArgs e) => Mark(e.FullPath);

    private static void Mark(string path)
    {
        if (!path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || Ignored(path)) return;
        lock (s_lock) s_dirty[path] = DateTime.UtcNow;
    }

    private static bool Ignored(string path)
    {
        string p = path.Replace('/', '\\');
        return p.Contains(@"\bin\", StringComparison.OrdinalIgnoreCase) || p.Contains(@"\obj\", StringComparison.OrdinalIgnoreCase)
            || p.Contains(@"\.godot\", StringComparison.OrdinalIgnoreCase) || p.Contains(@"\.git\", StringComparison.OrdinalIgnoreCase)
            || p.Contains(@"\.vs\", StringComparison.OrdinalIgnoreCase) || p.Contains("Bureautique-app", StringComparison.OrdinalIgnoreCase)
            || p.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".Designer.cs", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Appelé par WorkTracker toutes les 5 s (fil de l'interface).</summary>
    public static async void Tick(bool working)
    {
        if (!ClassNet.Settings.CodeBonus || s_busy) return;
        List<string> ready;
        lock (s_lock)
        {
            // On attend 2 s après le dernier enregistrement (les éditeurs écrivent parfois en plusieurs fois).
            ready = s_dirty.Where(kv => DateTime.UtcNow - kv.Value > TimeSpan.FromSeconds(2)).Select(kv => kv.Key).ToList();
            foreach (var p in ready) s_dirty.Remove(p);
        }
        s_busy = true;
        try
        {
            if (ready.Count > 0)
            {
                var results = await Task.Run(() => ready.Select(Analyze).ToList());
                foreach (var (path, lines, error) in results)
                {
                    if (error) { LastStatus = $"⚠ {Path.GetFileName(path)} : erreur de syntaxe, ses lignes compteront une fois corrigée."; continue; }
                    int old;
                    bool known;
                    lock (s_lock) { known = s_counts.TryGetValue(path, out old); s_counts[path] = lines; }
                    if (!known) { LastStatus = $"{Path.GetFileName(path)} : suivi (les prochaines lignes compteront)."; continue; }
                    int added = lines - old;
                    if (added > 0 && working)
                    {
                        PendingLines += Math.Min(added, MaxLinesPerSave);
                        LastStatus = $"✅ {Path.GetFileName(path)} : +{Math.Min(added, MaxLinesPerSave)} ligne{(added > 1 ? "s" : "")} sans erreur.";
                    }
                }
                Changed?.Invoke();
            }

            // Envoi au serveur (une fois par minute au plus, par paquets de 10 lignes).
            if (PendingLines >= 10 && DateTime.UtcNow >= s_nextClaim && ClassNet.Ready)
            {
                s_nextClaim = DateTime.UtcNow.AddSeconds(60);
                int lines = Math.Min(PendingLines, 20) / 10 * 10;
                int gain = await ClassNet.ClaimCodeBonusAsync(lines);
                if (gain > 0)
                {
                    PendingLines -= gain / 5 * 10;
                    SessionBonus += gain;
                    ToastWindow.Notify($"+{gain} points bonus : {gain / 5 * 10} lignes de code sans erreur !");
                }
                else if (PendingLines > 200) PendingLines = 0;   // plafond du jour atteint : on n'accumule pas à l'infini
                Changed?.Invoke();
            }
        }
        finally { s_busy = false; }
    }

    /// <summary>Lignes utiles du fichier, et s'il contient une erreur de syntaxe C#.</summary>
    private static (string Path, int Lines, bool Error) Analyze(string path)
    {
        try
        {
            string text;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(stream))
                text = reader.ReadToEnd();
            var tree = CSharpSyntaxTree.ParseText(text);
            bool error = tree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error);
            int lines = 0;
            foreach (var raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("//") || line.StartsWith("/*") || line.StartsWith("*") || line is "{" or "}" or "};" or "});" or ")") continue;
                lines++;
            }
            return (path, lines, error);
        }
        catch { return (path, 0, true); }
    }
}
