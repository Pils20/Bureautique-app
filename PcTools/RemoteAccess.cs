using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace BureautiqueApp.PcTools;

/// <summary>
/// Accès à distance avec RustDesk (open source, chiffré) : installation par winget, identifiant de ce PC,
/// état du service Windows qui permet de se connecter même quand personne n'est devant le PC.
/// Le mot de passe n'est jamais lu ni stocké par le launcher : il se règle dans RustDesk.
/// </summary>
public static class RemoteAccess
{
    public const string WingetId = "RustDesk.RustDesk";
    public const string ServiceName = "RustDesk";
    public const string ChromeRemoteUrl = "https://remotedesktop.google.com/access";
    public const string IosAppUrl = "https://apps.apple.com/app/id1581225015";

    /// <summary>rustdesk.exe installé, ou null.</summary>
    public static string? FindExe()
    {
        foreach (var root in new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
        })
        {
            if (string.IsNullOrEmpty(root)) continue;
            string exe = Path.Combine(root, "RustDesk", "rustdesk.exe");
            if (File.Exists(exe)) return exe;
        }
        return null;
    }

    /// <summary>Installe ou met à jour RustDesk dans une console visible (winget, version officielle).</summary>
    public static void InstallOrUpdate()
    {
        string script = $$"""
            $ErrorActionPreference = 'Continue'
            Write-Host '=== RustDesk (officiel) : installation / mise a jour ===' -ForegroundColor Cyan
            winget install -e --id {{WingetId}} --accept-source-agreements --accept-package-agreements --disable-interactivity
            if ($LASTEXITCODE -ne 0) { winget upgrade -e --id {{WingetId}} --accept-source-agreements --accept-package-agreements --disable-interactivity }
            Write-Host ''
            Write-Host '=== Termine ! Retourne dans le launcher et clique sur Actualiser. ===' -ForegroundColor Green
            """;
        string file = Path.Combine(Path.GetTempPath(), "blopb-rustdesk-install.ps1");
        File.WriteAllText(file, script, new UTF8Encoding(true));
        Process.Start(new ProcessStartInfo(LocalAi.LocalAiLauncher.PowerShellPath, $"-NoExit -ExecutionPolicy Bypass -File \"{file}\"")
        {
            UseShellExecute = false, CreateNoWindow = false,
        })?.Dispose();
    }

    /// <summary>Identifiant RustDesk de ce PC (à taper sur le téléphone), ou null s'il n'est pas encore connu.</summary>
    public static async Task<string?> ReadIdAsync()
    {
        string? exe = FindExe();
        if (exe != null)
        {
            try
            {
                var psi = new ProcessStartInfo(exe, "--get-id") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
                using var p = Process.Start(psi);
                if (p != null)
                {
                    var read = p.StandardOutput.ReadToEndAsync();
                    if (await Task.WhenAny(read, Task.Delay(5000)) == read)
                    {
                        string id = new string((await read).Where(char.IsDigit).ToArray());
                        if (id.Length >= 6) return id;
                    }
                    else { try { p.Kill(); } catch { } }
                }
            }
            catch { }
        }

        // Plan B : le fichier de réglages de RustDesk de ton compte Windows.
        try
        {
            string toml = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"RustDesk\config\RustDesk.toml");
            if (File.Exists(toml))
            {
                var m = Regex.Match(File.ReadAllText(toml), @"^\s*id\s*=\s*'(\d+)'", RegexOptions.Multiline);
                if (m.Success) return m.Groups[1].Value;
            }
        }
        catch { }
        return null;
    }

    /// <summary>État du service RustDesk : « RUNNING », « STOPPED »… ou null s'il n'est pas installé.</summary>
    public static async Task<string?> ServiceStateAsync()
    {
        try
        {
            var psi = new ProcessStartInfo("sc.exe", $"query {ServiceName}") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            using var p = Process.Start(psi);
            if (p == null) return null;
            string output = await p.StandardOutput.ReadToEndAsync();
            await p.WaitForExitAsync();
            // « ÉTAT : 4  RUNNING » : le mot de l'état reste en anglais, quelle que soit la langue de Windows.
            var m = Regex.Match(output, @"\b(RUNNING|STOPPED|START_PENDING|STOP_PENDING|PAUSED)\b");
            return m.Success ? m.Groups[1].Value : null;
        }
        catch { return null; }
    }

    /// <summary>Démarre ou arrête le service (Windows demande l'autorisation administrateur).</summary>
    public static bool SetService(bool run)
    {
        try
        {
            string cmd = run ? $"/c sc config {ServiceName} start= auto && sc start {ServiceName}" : $"/c sc stop {ServiceName}";
            Process.Start(new ProcessStartInfo("cmd.exe", cmd) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden })?.Dispose();
            return true;
        }
        catch (System.ComponentModel.Win32Exception) { return false; }   // autorisation refusée
    }

    public static void Open(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose(); } catch { }
    }
}
