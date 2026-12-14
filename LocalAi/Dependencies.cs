using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace BureautiqueApp.LocalAi;

/// <summary>État d'une dépendance de l'onglet IA locale.</summary>
public sealed record DependencyStatus(
    string Key,
    string Name,
    bool Required,
    bool Found,
    string Detail,          // version / chemin si trouvé, raison sinon
    string? InstallCommand, // commande PowerShell d'installation (null = pas d'installation automatique)
    bool CanChooseFolder,   // l'installeur accepte un dossier d'installation
    string? Website,        // page officielle (si l'installation auto n'est pas possible)
    string? OpenPath);      // exe / dossier à ouvrir quand c'est installé

/// <summary>
/// Vérifie ce qu'il faut pour l'IA locale : LM Studio, son outil lms, Claude Code, WebView2 (terminal intégré),
/// au moins un modèle, et en option VS Code et Git. Marche sur n'importe quel PC (rien n'est propre à celui de Léo).
/// </summary>
public static class Dependencies
{
    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static string ProgramFiles => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

    /// <param name="modelCount">Nombre de modèles LM Studio trouvés (null = pas encore lu).</param>
    public static List<DependencyStatus> Check(string lmsCustom, string claudeCustom, int? modelCount)
    {
        var list = new List<DependencyStatus>();

        // --- LM Studio (l'appli) ---
        var lmApp = FindApp("LM Studio", new[]
        {
            Path.Combine(LocalAppData, "Programs", "LM Studio", "LM Studio.exe"),
            Path.Combine(LocalAppData, "Programs", "lm-studio", "LM Studio.exe"),
            Path.Combine(ProgramFiles, "LM Studio", "LM Studio.exe"),
        });
        list.Add(new DependencyStatus("lmstudio", "LM Studio", true, lmApp.Found,
            lmApp.Found ? Join(lmApp.Version, lmApp.Path) : "Le logiciel qui fait tourner les modèles",
            Winget("ElementLabs.LMStudio"), true, "https://lmstudio.ai/download", lmApp.Path));

        // --- lms (outil en ligne de commande, installé avec LM Studio) ---
        string? lms = LocalAiLauncher.FindLms(lmsCustom);
        list.Add(new DependencyStatus("lms", "Outil lms (LM Studio)", true, lms != null,
            lms ?? (lmApp.Found ? "Ouvre LM Studio une fois : il s'installe tout seul" : "Installé avec LM Studio"),
            null, false, null, lms == null ? null : Path.GetDirectoryName(lms)));

        // --- Au moins un modèle ---
        bool models = modelCount is > 0;
        list.Add(new DependencyStatus("model", "Modèle d'IA", true, models,
            modelCount == null ? "Lecture…" : models ? $"{modelCount} modèle(s) installé(s)" : "Aucun : télécharge-en un ci-dessous (Modèles installés)",
            null, false, null, null));

        // --- Claude Code ---
        string? claude = LocalAiLauncher.FindClaude(claudeCustom);
        list.Add(new DependencyStatus("claude", "Claude Code", true, claude != null,
            claude != null ? Join(QuickVersion(claude), claude) : "L'agent qui lit et modifie tes fichiers",
            "irm https://claude.ai/install.ps1 | iex", false, "https://code.claude.com/docs/en/setup",
            claude == null ? null : Path.GetDirectoryName(claude)));

        // --- WebView2 (terminal intégré) ---
        string? webview = WebView2Version();
        list.Add(new DependencyStatus("webview2", "WebView2 (terminal intégré)", true, webview != null,
            webview != null ? "Version " + webview : "Moteur d'Edge pour le terminal (déjà dans Windows 11)",
            Winget("Microsoft.EdgeWebView2Runtime"), false, "https://developer.microsoft.com/microsoft-edge/webview2/", null));

        // --- Optionnels ---
        var vscode = FindApp("Microsoft Visual Studio Code", new[]
        {
            Path.Combine(LocalAppData, "Programs", "Microsoft VS Code", "Code.exe"),
            Path.Combine(ProgramFiles, "Microsoft VS Code", "Code.exe"),
        });
        list.Add(new DependencyStatus("vscode", "Visual Studio Code", false, vscode.Found,
            vscode.Found ? Join(vscode.Version, vscode.Path) : "Optionnel : pour relire ce que Claude Code modifie",
            Winget("Microsoft.VisualStudioCode"), true, "https://code.visualstudio.com/", vscode.Path));

        var git = FindApp("Git", new[] { Path.Combine(ProgramFiles, "Git", "cmd", "git.exe"), Path.Combine(ProgramFiles, "Git", "bin", "git.exe") },
                          exactName: true);
        if (!git.Found && FindInPath("git.exe") is { } gitPath) git = (true, null, gitPath);
        list.Add(new DependencyStatus("git", "Git", false, git.Found,
            git.Found ? Join(git.Version, git.Path) : "Optionnel : historique des modifications (GitHub Desktop l'utilise aussi)",
            Winget("Git.Git"), true, "https://git-scm.com/download/win", git.Path));

        return list;
    }

    private static string Winget(string id) =>
        $"winget install --id {id} -e --accept-package-agreements --accept-source-agreements";

    /// <summary>Commande finale, avec le dossier d'installation choisi quand l'installeur le permet.</summary>
    public static string BuildInstallCommand(DependencyStatus d, string? folder)
    {
        string cmd = d.InstallCommand ?? "";
        if (folder != null && d.CanChooseFolder && cmd.StartsWith("winget", StringComparison.Ordinal))
            cmd += $" --location '{folder.Replace("'", "''")}'";
        return cmd;
    }

    public static bool HasWinget() =>
        File.Exists(Path.Combine(LocalAppData, "Microsoft", "WindowsApps", "winget.exe")) || FindInPath("winget.exe") != null;

    private static string Join(string? version, string? path) =>
        string.Join("  ·  ", new[] { version == null ? null : "v" + version.TrimStart('v'), path }.Where(s => !string.IsNullOrEmpty(s)));

    // =====================================================================
    //  Recherche des logiciels (fichiers connus + liste « Programmes installés » de Windows)
    // =====================================================================

    private static (bool Found, string? Version, string? Path) FindApp(string displayName, IEnumerable<string> candidates, bool exactName = false)
    {
        foreach (var c in candidates)
            if (File.Exists(c)) return (true, FileVersion(c) ?? UninstallEntry(displayName, exactName)?.Version, c);
        var entry = UninstallEntry(displayName, exactName);
        if (entry != null) return (true, entry.Value.Version, entry.Value.Location);
        return (false, null, null);
    }

    private static string? FileVersion(string path)
    {
        try
        {
            var v = FileVersionInfo.GetVersionInfo(path);
            return string.IsNullOrWhiteSpace(v.ProductVersion) ? null : v.ProductVersion.Split('+', ' ')[0];
        }
        catch
        {
            return null;
        }
    }

    private static (string? Version, string? Location)? UninstallEntry(string displayName, bool exact)
    {
        if (!OperatingSystem.IsWindows()) return null;
        var roots = new (Microsoft.Win32.RegistryKey Hive, string Path)[]
        {
            (Microsoft.Win32.Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Uninstall"),
            (Microsoft.Win32.Registry.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Uninstall"),
            (Microsoft.Win32.Registry.LocalMachine, @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
        };
        foreach (var (hive, path) in roots)
        {
            try
            {
                using var key = hive.OpenSubKey(path);
                if (key == null) continue;
                foreach (var sub in key.GetSubKeyNames())
                {
                    using var app = key.OpenSubKey(sub);
                    if (app?.GetValue("DisplayName") is not string name) continue;
                    bool match = exact ? name.Equals(displayName, StringComparison.OrdinalIgnoreCase)
                                       : name.StartsWith(displayName, StringComparison.OrdinalIgnoreCase);
                    if (!match) continue;
                    string? loc = app.GetValue("InstallLocation") as string;
                    return (app.GetValue("DisplayVersion") as string, string.IsNullOrWhiteSpace(loc) ? null : loc);
                }
            }
            catch
            {
            }
        }
        return null;
    }

    /// <summary>Version de WebView2 installée (clé « pv » de son registre), null si absent.</summary>
    private static string? WebView2Version()
    {
        if (!OperatingSystem.IsWindows()) return null;
        const string id = "{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
        var keys = new (Microsoft.Win32.RegistryKey Hive, string Path)[]
        {
            (Microsoft.Win32.Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\" + id),
            (Microsoft.Win32.Registry.LocalMachine, @"SOFTWARE\Microsoft\EdgeUpdate\Clients\" + id),
            (Microsoft.Win32.Registry.CurrentUser, @"Software\Microsoft\EdgeUpdate\Clients\" + id),
        };
        foreach (var (hive, path) in keys)
        {
            try
            {
                using var k = hive.OpenSubKey(path);
                if (k?.GetValue("pv") is string pv && pv.Length > 0 && pv != "0.0.0.0") return pv;
            }
            catch
            {
            }
        }
        return null;
    }

    /// <summary>« claude --version » en moins de 3 s (sinon on n'affiche pas de version).</summary>
    private static string? QuickVersion(string exe)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(exe, "--version")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8,
            });
            if (p == null) return null;
            var read = p.StandardOutput.ReadLineAsync();
            if (!read.Wait(3000)) { try { p.Kill(); } catch { } return null; }
            string line = read.Result ?? "";
            var m = System.Text.RegularExpressions.Regex.Match(line, @"\d+\.\d+\.\d+");
            return m.Success ? m.Value : null;
        }
        catch
        {
            return null;
        }
    }

    private static string? FindInPath(string exe)
    {
        foreach (var dir in LocalAiLauncher.FreshPath().Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                string p = Path.Combine(dir.Trim().Trim('"'), exe);
                if (File.Exists(p)) return p;
            }
            catch
            {
            }
        }
        return null;
    }
}
