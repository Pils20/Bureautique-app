using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace BureautiqueApp.PcTools;

/// <summary>Une catégorie de fichiers jetables (temporaires, caches…).</summary>
public sealed class CleanTarget
{
    public string Key { get; init; } = "";
    public string Name { get; init; } = "";
    public string Hint { get; init; } = "";
    public string[] Folders { get; init; } = Array.Empty<string>();
    public bool RecycleBin { get; init; }
    public bool NeedsAdmin { get; init; }
    public bool DefaultChecked { get; init; } = true;
    public long Size { get; set; } = -1;   // -1 = pas encore calculé
}

/// <summary>
/// Nettoyage du disque : on calcule d'abord la place, on ne supprime qu'après confirmation.
/// Seulement des fichiers jetables (Windows ou les jeux les recréent au besoin).
/// Les fichiers utilisés en ce moment sont simplement sautés.
/// </summary>
public static class DiskCleaner
{
    private static string Local(string sub) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), sub);
    private static string Common(string sub) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), sub);
    private static string Win(string sub) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), sub);

    public static List<CleanTarget> Targets() => new()
    {
        new() { Key = "temp", Name = "Fichiers temporaires", Hint = "Ton dossier TEMP (installations, extractions…)", Folders = new[] { Path.GetTempPath() } },
        new() { Key = "wintemp", Name = "Temporaires de Windows", Hint = "C:\\Windows\\Temp", Folders = new[] { Win("Temp") }, NeedsAdmin = true },
        new() { Key = "dxcache", Name = "Cache des shaders DirectX", Hint = "Recréé automatiquement au prochain lancement des jeux", Folders = new[] { Local("D3DSCache") } },
        new() { Key = "amd", Name = "Cache des shaders AMD", Hint = "DxCache, DxcCache, VkCache, GLCache", DefaultChecked = false,
                Folders = new[] { Local(@"AMD\DxCache"), Local(@"AMD\DxcCache"), Local(@"AMD\VkCache"), Local(@"AMD\GLCache") } },
        new() { Key = "nvidia", Name = "Cache des shaders NVIDIA", Hint = "DXCache, GLCache, NV_Cache", DefaultChecked = false,
                Folders = new[] { Local(@"NVIDIA\DXCache"), Local(@"NVIDIA\GLCache"), Common(@"NVIDIA Corporation\NV_Cache") } },
        new() { Key = "wu", Name = "Téléchargements Windows Update", Hint = "Mises à jour déjà installées", Folders = new[] { Win(@"SoftwareDistribution\Download") }, NeedsAdmin = true },
        new() { Key = "thumbs", Name = "Miniatures de l'Explorateur", Hint = "Aperçus des images, recréés au besoin", DefaultChecked = false,
                Folders = new[] { Local(@"Microsoft\Windows\Explorer") } },
        new() { Key = "crash", Name = "Rapports d'erreurs", Hint = "Rapports de plantage déjà envoyés", Folders = new[] { Common(@"Microsoft\Windows\WER\ReportArchive"), Local(@"CrashDumps") } },
        new() { Key = "bin", Name = "Corbeille", Hint = "Vide la corbeille de tous les disques", RecycleBin = true, DefaultChecked = false },
    };

    /// <summary>Calcule la taille de chaque catégorie (en arrière-plan).</summary>
    public static Task MeasureAsync(IEnumerable<CleanTarget> targets) => Task.Run(() =>
    {
        foreach (var t in targets)
            t.Size = t.RecycleBin ? RecycleBinSize() : t.Folders.Sum(f => FolderSize(f, t.Key));
    });

    /// <summary>Supprime le contenu des catégories. Renvoie l'espace libéré (octets).</summary>
    public static Task<long> CleanAsync(IEnumerable<CleanTarget> targets) => Task.Run(() =>
    {
        long freed = 0;
        foreach (var t in targets)
        {
            if (t.RecycleBin)
            {
                long before = RecycleBinSize();
                SHEmptyRecycleBin(IntPtr.Zero, null, 0x1 | 0x2 | 0x4);   // sans confirmation, sans fenêtre, sans son
                freed += before - RecycleBinSize();
                continue;
            }
            foreach (var folder in t.Folders) freed += DeleteContents(folder, t.Key);
        }
        return freed;
    });

    private static IEnumerable<string> Files(string folder, string key)
    {
        if (!Directory.Exists(folder)) return Enumerable.Empty<string>();
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        // Miniatures : seulement les fichiers de cache, pas le reste du dossier Explorer.
        string pattern = key == "thumbs" ? "thumbcache_*.db" : "*";
        try { return Directory.EnumerateFiles(folder, pattern, options); }
        catch { return Enumerable.Empty<string>(); }
    }

    private static long FolderSize(string folder, string key)
    {
        long total = 0;
        foreach (var file in Files(folder, key))
        {
            try { total += new FileInfo(file).Length; } catch { }
        }
        return total;
    }

    private static long DeleteContents(string folder, string key)
    {
        long freed = 0;
        foreach (var file in Files(folder, key).ToList())
        {
            try
            {
                long size = new FileInfo(file).Length;
                File.Delete(file);
                freed += size;
            }
            catch { /* fichier utilisé ou protégé : on le laisse */ }
        }
        if (key != "thumbs")
        {
            // Dossiers vides restants (du plus profond au moins profond). Le dossier lui-même est gardé.
            try
            {
                foreach (var dir in Directory.EnumerateDirectories(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
                                             .OrderByDescending(d => d.Length).ToList())
                {
                    try { Directory.Delete(dir, false); } catch { }
                }
            }
            catch { }
        }
        return freed;
    }

    public static string Format(long bytes) => bytes switch
    {
        < 0 => "…",
        < 1024 * 1024 => $"{bytes / 1024.0:0} Ko",
        < 1024L * 1024 * 1024 => $"{bytes / 1024.0 / 1024:0.#} Mo",
        _ => $"{bytes / 1024.0 / 1024 / 1024:0.##} Go",
    };

    private static long RecycleBinSize()
    {
        var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
        return SHQueryRecycleBin(null, ref info) == 0 ? info.i64Size : 0;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBin(string? rootPath, ref SHQUERYRBINFO info);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBin(IntPtr hwnd, string? rootPath, uint flags);
}
