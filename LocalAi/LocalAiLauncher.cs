using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace BureautiqueApp.LocalAi;

/// <summary>Un profil d'IA locale : quel modèle LM Studio, avec quel contexte, pour Claude Code.</summary>
public class LocalAiProfile
{
    public string Name { get; set; } = "Nouveau profil";
    public string Model { get; set; } = "";
    public int Context { get; set; } = 131072;          // DOIT être le même dans LM Studio et Claude Code
    public int TimeoutMinutes { get; set; } = 60;       // délai max d'une requête (10 min par défaut chez Claude Code)
    public int MaxOutputTokens { get; set; } = 16384;

    /// <summary>
    /// Autorisations de Claude Code : « acceptEdits » (lit et modifie les fichiers du dossier sans demander,
    /// demande pour les commandes), « bypassPermissions » (ne demande plus rien), « default » (demande tout).
    /// Le mode « auto » ne marche pas en local : son vérificateur de sécurité est un modèle Claude en ligne,
    /// que LM Studio n'a pas → c'est lui qui affichait « cannot determine the safety ».
    /// </summary>
    public string PermissionMode { get; set; } = "acceptEdits";

    public static readonly (string Mode, string Label)[] PermissionModes =
    {
        ("acceptEdits", "Modifs auto (demande pour les commandes)"),
        ("bypassPermissions", "Tout autoriser (ne demande plus rien)"),
        ("default", "Tout demander"),
    };

    public LocalAiProfile Clone() => (LocalAiProfile)MemberwiseClone();
}

/// <summary>Réglages de l'onglet IA locale (sauvegardés dans config.json).</summary>
public class LocalAiSettings
{
    public List<LocalAiProfile> Profiles { get; set; } = new();
    public string SelectedProfile { get; set; } = "";
    public string WorkingFolder { get; set; } = "";
    public int Port { get; set; } = 1234;
    public string LmsPath { get; set; } = "";       // vide = recherche automatique
    public string ClaudePath { get; set; } = "";    // vide = recherche automatique
    public bool AutoLoadModel { get; set; } = true; // charge le bon modèle avant de lancer Claude Code
    public double FontSize { get; set; } = 14;

    // Optimisation VRAM (réglage « couches dont les experts restent sur le CPU » de LM Studio)
    public int MoeCpuLayers { get; set; } = 41;
    public int MoeMaxLayers { get; set; } = 41;
    public double VramMarginGb { get; set; } = 2.5;
    public List<BenchResult> Benchmarks { get; set; } = new();

    /// <summary>Premier lancement : les deux profils de Léo (mêmes réglages que ses .bat corrigés).</summary>
    public void EnsureDefaults()
    {
        if (Profiles.Count == 0)
        {
            Profiles.Add(new LocalAiProfile { Name = "Qwen4 Q4 (rapide)", Model = "qwen4-35b-a3b-uncensored", Context = 131072 });
            Profiles.Add(new LocalAiProfile { Name = "Qwen4 Q6 (précis)", Model = "qwen/qwen4-35b-a3b", Context = 65536 });
        }
        if (Profiles.All(p => p.Name != SelectedProfile)) SelectedProfile = Profiles[0].Name;
        if (string.IsNullOrWhiteSpace(WorkingFolder))
        {
            string docs = System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyDocuments);
            string claude = Path.Combine(docs, "claude");
            WorkingFolder = Directory.Exists(claude) ? claude : docs;
        }
        if (Port <= 0 || Port > 65535) Port = 1234;
        FontSize = Math.Clamp(FontSize, 9, 28);
        if (MoeMaxLayers < 1) MoeMaxLayers = 41;
        MoeCpuLayers = Math.Clamp(MoeCpuLayers, 0, MoeMaxLayers);
        VramMarginGb = Math.Clamp(VramMarginGb, 0.5, 8);
    }
}

/// <summary>Tout ce qu'il faut pour lancer Claude Code branché sur LM Studio.</summary>
public static class LocalAiLauncher
{
    private static string Home => System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile);

    public static string PowerShellPath
    {
        get
        {
            string p = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.System),
                                    "WindowsPowerShell", "v1.0", "powershell.exe");
            return File.Exists(p) ? p : "powershell.exe";
        }
    }

    /// <summary>claude.exe : réglage perso, sinon l'installation standard, sinon le PATH.</summary>
    public static string? FindClaude(string custom)
    {
        if (!string.IsNullOrWhiteSpace(custom) && File.Exists(custom)) return custom;
        string std = Path.Combine(Home, ".local", "bin", "claude.exe");
        if (File.Exists(std)) return std;
        return FindInPath("claude.exe") ?? FindInPath("claude.cmd");
    }

    /// <summary>lms.exe (l'outil en ligne de commande de LM Studio).</summary>
    public static string? FindLms(string custom)
    {
        if (!string.IsNullOrWhiteSpace(custom) && File.Exists(custom)) return custom;
        string std = Path.Combine(Home, ".lmstudio", "bin", "lms.exe");
        if (File.Exists(std)) return std;
        return FindInPath("lms.exe");
    }

    private static string? FindInPath(string exe)
    {
        foreach (var dir in FreshPath().Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                string p = Path.Combine(dir.Trim().Trim('"'), exe);
                if (File.Exists(p)) return p;
            }
            catch { }
        }
        return null;
    }

    /// <summary>
    /// PATH « tout frais » lu dans le registre (machine + utilisateur), comme un nouveau terminal :
    /// si tu installes un outil pendant que BlopbLauncher tourne, il est quand même trouvé.
    /// </summary>
    public static string FreshPath()
    {
        var parts = new List<string>();
        void Add(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            foreach (var p in System.Environment.ExpandEnvironmentVariables(value).Split(';', StringSplitOptions.RemoveEmptyEntries))
                if (!parts.Contains(p, StringComparer.OrdinalIgnoreCase)) parts.Add(p);
        }
        try
        {
            if (OperatingSystem.IsWindows())
            {
                using var machine = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Environment");
                Add(machine?.GetValue("Path", "", Microsoft.Win32.RegistryValueOptions.DoNotExpandEnvironmentNames) as string);
                using var user = Microsoft.Win32.Registry.CurrentUser.OpenSubKey("Environment");
                Add(user?.GetValue("Path", "", Microsoft.Win32.RegistryValueOptions.DoNotExpandEnvironmentNames) as string);
            }
        }
        catch { }
        Add(System.Environment.GetEnvironmentVariable("PATH"));
        Add(Path.Combine(Home, ".local", "bin"));
        Add(Path.Combine(Home, ".lmstudio", "bin"));
        return string.Join(';', parts);
    }

    /// <summary>Les variables de Claude Code pour un profil (les mêmes que dans les .bat corrigés).</summary>
    public static Dictionary<string, string?> Environment(LocalAiProfile p, int port)
    {
        string model = p.Model.Trim();
        return new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["PATH"] = FreshPath(),
            // Connexion à LM Studio (API compatible Anthropic)
            ["ANTHROPIC_BASE_URL"] = $"http://127.0.0.1:{port}",
            ["ANTHROPIC_AUTH_TOKEN"] = "lmstudio",
            ["ANTHROPIC_API_KEY"] = null,                      // supprimée : jamais de vraie clé envoyée au serveur local
            // Le même modèle partout (y compris les tâches de fond et les sous-agents)
            ["ANTHROPIC_MODEL"] = model,
            ["ANTHROPIC_DEFAULT_OPUS_MODEL"] = model,
            ["ANTHROPIC_DEFAULT_SONNET_MODEL"] = model,
            ["ANTHROPIC_DEFAULT_HAIKU_MODEL"] = model,
            ["CLAUDE_CODE_SUBAGENT_MODEL"] = model,
            // Les deux causes des erreurs « au bout de 10 minutes »
            ["API_TIMEOUT_MS"] = ((long)Math.Max(1, p.TimeoutMinutes) * 60_000).ToString(),
            ["CLAUDE_CODE_MAX_CONTEXT_TOKENS"] = p.Context.ToString(),
            ["CLAUDE_CODE_MAX_OUTPUT_TOKENS"] = p.MaxOutputTokens.ToString(),
            // « Waiting for API response · will retry » : avec un serveur local, Claude Code coupe une réponse
            // qui n'envoie rien pendant 5 minutes (le temps que le modèle lise un gros dossier) puis réessaie.
            // On laisse 30 minutes (le maximum) au lieu de 5.
            ["CLAUDE_STREAM_IDLE_TIMEOUT_MS"] = "1800000",
            ["API_FORCE_IDLE_TIMEOUT"] = "0",
            // Conseillé par LM Studio + moins de requêtes inutiles au modèle local
            ["CLAUDE_CODE_ATTRIBUTION_HEADER"] = "0",
            ["CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC"] = "1",
            // Couleurs complètes dans le terminal intégré
            ["COLORTERM"] = "truecolor",
        };
    }

    /// <summary>Script PowerShell de démarrage d'un onglet (encodé, donc aucun souci de guillemets).</summary>
    public static string PowerShellArguments(LocalAiProfile p, string? claudeExe, bool startClaude)
    {
        var s = new StringBuilder();
        s.AppendLine("[Console]::OutputEncoding = [Text.Encoding]::UTF8");
        s.AppendLine($"$Host.UI.RawUI.WindowTitle = {Quote((startClaude ? "Claude Code - " : "PowerShell - ") + p.Name)}");
        string mode = LocalAiProfile.PermissionModes.Any(m => m.Mode == p.PermissionMode) ? p.PermissionMode : "acceptEdits";
        // « claude » lance toujours la bonne version avec le bon mode d'autorisations.
        if (claudeExe != null) s.AppendLine($"function global:claude {{ & {Quote(claudeExe)} --permission-mode {mode} @args }}");
        else s.AppendLine($"function global:claude {{ & (Get-Command claude.exe -CommandType Application | Select-Object -First 1).Source --permission-mode {mode} @args }}");
        s.AppendLine($"Write-Host {Quote($"  IA locale : {p.Name}")} -ForegroundColor Magenta");
        s.AppendLine($"Write-Host {Quote($"  Modèle {p.Model} · contexte {p.Context} tokens · délai {p.TimeoutMinutes} min")} -ForegroundColor DarkGray");
        if (mode == "bypassPermissions")
            s.AppendLine("Write-Host '  Mode « Tout autoriser » : Claude Code ne demande plus rien. Garde ton projet sur Git pour pouvoir revenir en arrière.' -ForegroundColor Yellow");
        if (startClaude)
        {
            s.AppendLine("Write-Host ''");
            s.AppendLine("claude");
            s.AppendLine("Write-Host ''");
            s.AppendLine("Write-Host '  Claude Code fermé. Tape « claude » pour le relancer.' -ForegroundColor DarkGray");
        }
        else
        {
            s.AppendLine("Write-Host '  Tape « claude » pour lancer Claude Code avec ce profil.' -ForegroundColor DarkGray");
        }
        string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(s.ToString()));
        return $"-NoLogo -NoExit -EncodedCommand {encoded}";
    }

    /// <summary>PowerShell qui exécute un script puis reste ouvert (installations, lms get…).</summary>
    public static string PowerShellScriptArguments(string title, string script)
    {
        var s = new StringBuilder();
        s.AppendLine("[Console]::OutputEncoding = [Text.Encoding]::UTF8");
        s.AppendLine($"$Host.UI.RawUI.WindowTitle = {Quote(title)}");
        s.AppendLine($"Write-Host {Quote("  " + title)} -ForegroundColor Magenta");
        s.AppendLine($"Write-Host {Quote("  > " + script)} -ForegroundColor DarkGray");
        s.AppendLine("Write-Host ''");
        s.AppendLine(script);
        s.AppendLine("Write-Host ''");
        s.AppendLine("Write-Host '  Terminé. Clique « Revérifier » dans le launcher, puis ferme cet onglet.' -ForegroundColor Green");
        string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(s.ToString()));
        return $"-NoLogo -NoExit -EncodedCommand {encoded}";
    }

    private static string Quote(string text) => "'" + text.Replace("'", "''") + "'";

    /// <summary>Même chose, mais dans une fenêtre Windows séparée (Terminal Windows ou console).</summary>
    public static void StartExternal(LocalAiProfile p, int port, string? claudeExe, string folder)
    {
        var psi = new ProcessStartInfo(PowerShellPath, PowerShellArguments(p, claudeExe, true))
        {
            UseShellExecute = false,
            WorkingDirectory = Directory.Exists(folder) ? folder : Home,
        };
        foreach (var kv in Environment(p, port))
        {
            if (kv.Value == null) psi.Environment.Remove(kv.Key);
            else psi.Environment[kv.Key] = kv.Value;
        }
        Process.Start(psi)?.Dispose();
    }
}
