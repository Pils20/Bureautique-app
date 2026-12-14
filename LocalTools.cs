using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace BureautiqueApp;

/// <summary>Un outil d'IA locale déposé par l'utilisateur (dossier, .bat, .exe…) et l'adresse de son interface web.</summary>
public class LocalTool
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";        // dossier ou fichier déposé
    public string LaunchFile { get; set; } = "";  // ce qu'on lance (.bat, .cmd, .exe, .ps1)
    public string Url { get; set; } = "http://127.0.0.1:7860";
}

/// <summary>Trouve quoi lancer dans ce qui a été déposé, et une adresse probable.</summary>
public static class LocalToolDetector
{
    // Noms de lanceurs les plus courants des outils d'IA locaux, du plus probable au moins probable.
    private static readonly string[] Preferred =
    {
        "run.bat", "start.bat", "launch.bat", "webui-user.bat", "webui.bat", "run_gpu.bat", "run_amd_gpu.bat",
        "run_nvidia_gpu.bat", "run_directml.bat", "start_windows.bat", "windows_run.bat", "run_cpu.bat",
    };

    private static readonly string[] Launchable = { ".bat", ".cmd", ".exe", ".ps1" };

    public static LocalTool FromDrop(string path)
    {
        var tool = new LocalTool
        {
            Path = path,
            Name = System.IO.Path.GetFileNameWithoutExtension(path.TrimEnd('\\', '/')),
        };
        tool.LaunchFile = FindLaunchFile(path) ?? "";
        tool.Url = GuessUrl(path);
        return tool;
    }

    public static string? FindLaunchFile(string path)
    {
        if (File.Exists(path))
            return Launchable.Contains(System.IO.Path.GetExtension(path).ToLowerInvariant()) ? path : null;
        if (!Directory.Exists(path)) return null;

        // Dans le dossier lui-même, puis un niveau en dessous (ex. « installer\windows_run.bat »).
        foreach (var dir in new[] { path }.Concat(SafeDirs(path)))
        {
            foreach (var name in Preferred)
            {
                string f = System.IO.Path.Combine(dir, name);
                if (File.Exists(f)) return f;
            }
        }
        var candidates = SafeFiles(path)
            .Where(f => Launchable.Contains(System.IO.Path.GetExtension(f).ToLowerInvariant()))
            .Where(f => !System.IO.Path.GetFileName(f).Contains("uninstall", StringComparison.OrdinalIgnoreCase)
                     && !System.IO.Path.GetFileName(f).Contains("update", StringComparison.OrdinalIgnoreCase))
            .ToList();
        return candidates.Count == 1 ? candidates[0] : candidates.FirstOrDefault(f => f.EndsWith(".bat", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Adresse probable de l'interface : ComfyUI écoute sur 8188, la plupart des autres (Gradio) sur 7860.</summary>
    public static string GuessUrl(string path)
    {
        string n = path.ToLowerInvariant();
        if (n.Contains("comfy")) return "http://127.0.0.1:8188";
        if (n.Contains("fooocus")) return "http://127.0.0.1:7865";
        return "http://127.0.0.1:7860";
    }

    /// <summary>Ports à essayer quand l'adresse enregistrée ne répond pas.</summary>
    public static readonly int[] CommonPorts = { 7860, 7861, 7862, 7865, 8188, 8000, 8080, 9000 };

    private static IEnumerable<string> SafeDirs(string path)
    {
        try { return Directory.GetDirectories(path); } catch { return Array.Empty<string>(); }
    }

    private static IEnumerable<string> SafeFiles(string path)
    {
        try { return Directory.GetFiles(path); } catch { return Array.Empty<string>(); }
    }
}
