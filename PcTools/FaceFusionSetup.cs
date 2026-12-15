using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace BureautiqueApp.PcTools;

/// <summary>
/// FaceFusion officiel (github.com/facefusion/facefusion) : installation guidée, lancement, choix du modèle.
/// On suit la documentation officielle (conda + Python 3.12 + « install.py directml », qui marche sur AMD, NVIDIA et Intel).
/// Le logiciel est utilisé tel quel, avec ses protections d'origine.
/// </summary>
public static class FaceFusionSetup
{
    public const string DefaultFolder = @"C:\IA\facefusion";   // pas d'espace dans le chemin (conda n'aime pas)
    public const string Url = "http://127.0.0.1:7860";
    public const string LaunchName = "Lancer-BlopbLauncher.bat";

    public static bool IsInstalled(string folder) => File.Exists(Path.Combine(folder, "facefusion.py"));

    /// <summary>conda.exe de Miniconda (installé pour l'utilisateur ou pour tous), ou null.</summary>
    public static string? FindConda()
    {
        string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string common = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        return new[]
        {
            Path.Combine(user, @"miniconda3\Scripts\conda.exe"),
            Path.Combine(local, @"miniconda3\Scripts\conda.exe"),
            Path.Combine(common, @"miniconda3\Scripts\conda.exe"),
            Path.Combine(user, @"anaconda3\Scripts\conda.exe"),
        }.FirstOrDefault(File.Exists);
    }

    /// <summary>Installe ou met à jour, dans une console visible (on voit la progression ; ça peut prendre 10-20 min).</summary>
    public static void InstallOrUpdate(string folder)
    {
        string q(string s) => "'" + s.Replace("'", "''") + "'";
        string script = $$"""
            $ErrorActionPreference = 'Continue'
            $dir = {{q(folder)}}
            Write-Host '=== FaceFusion (officiel) : installation / mise a jour ===' -ForegroundColor Cyan
            Write-Host '1/4  Git, Miniconda et FFmpeg (winget)...' -ForegroundColor Yellow
            foreach ($id in 'Git.Git', 'Anaconda.Miniconda3', 'Gyan.FFmpeg') {
                winget install -e --id $id --accept-source-agreements --accept-package-agreements --disable-interactivity
            }
            $env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('Path', 'User')
            $conda = @("$env:USERPROFILE\miniconda3\Scripts\conda.exe", "$env:LOCALAPPDATA\miniconda3\Scripts\conda.exe",
                       "$env:ProgramData\miniconda3\Scripts\conda.exe", "$env:USERPROFILE\anaconda3\Scripts\conda.exe") |
                     Where-Object { Test-Path $_ } | Select-Object -First 1
            if (-not $conda) { Write-Host 'Miniconda introuvable. Relance l installation depuis le launcher.' -ForegroundColor Red; exit 1 }

            Write-Host '2/4  Environnement Python 3.12 "facefusion"...' -ForegroundColor Yellow
            if (-not (& $conda env list | Select-String '^facefusion\s')) {
                & $conda create -y -n facefusion -c conda-forge --override-channels python=3.12 pip=25.0
            }

            Write-Host '3/4  Code de FaceFusion (GitHub officiel)...' -ForegroundColor Yellow
            if (Test-Path (Join-Path $dir 'facefusion.py')) { git -C $dir pull }
            else {
                New-Item -ItemType Directory -Force -Path (Split-Path $dir) | Out-Null
                git clone https://github.com/facefusion/facefusion $dir
            }

            Write-Host '4/4  Dependances (DirectML : carte graphique AMD, NVIDIA ou Intel)...' -ForegroundColor Yellow
            & $conda run -n facefusion --no-capture-output --cwd $dir python install.py directml

            Write-Host ''
            Write-Host '=== Termine ! Retourne dans le launcher et clique sur Lancer. ===' -ForegroundColor Green
            """;
        string file = Path.Combine(Path.GetTempPath(), "blopb-facefusion-install.ps1");
        File.WriteAllText(file, script, new UTF8Encoding(true));
        Process.Start(new ProcessStartInfo(LocalAi.LocalAiLauncher.PowerShellPath, $"-NoExit -ExecutionPolicy Bypass -File \"{file}\"")
        {
            UseShellExecute = false, CreateNoWindow = false,
        })?.Dispose();
    }

    /// <summary>
    /// Écrit le lanceur (.bat) avec le modèle d'échange de visage choisi, et renvoie son chemin.
    /// Sans modèle choisi : celui par défaut de FaceFusion. Tous les modèles restent changeables dans son interface.
    /// </summary>
    public static string WriteLauncher(string folder, string conda, string model)
    {
        string modelArg = model.Length > 0 ? $" --face-swapper-model {model}" : "";
        string bat = $"""
            @echo off
            title FaceFusion
            echo FaceFusion demarre... l'interface s'ouvrira dans le launcher.
            "{conda}" run -n facefusion --no-capture-output --cwd "{folder}" python facefusion.py run{modelArg}
            """;
        string path = Path.Combine(folder, LaunchName);
        File.WriteAllText(path, bat.Replace("\n", "\r\n"), Encoding.Default);
        return path;
    }

    /// <summary>Liste des modèles d'échange de visage, lue dans l'aide de FaceFusion elle-même (toujours à jour).</summary>
    public static async Task<List<string>> ReadModelsAsync(string folder, string conda)
    {
        try
        {
            var psi = new ProcessStartInfo(conda, $"run -n facefusion --no-capture-output --cwd \"{folder}\" python facefusion.py run --help")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            };
            using var process = Process.Start(psi);
            if (process == null) return new();
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            return ParseModels(await output + "\n" + await errors);
        }
        catch { return new(); }
    }

    internal static List<string> ParseModels(string help)
    {
        var match = Regex.Match(help, @"--face-swapper-model\s+\{([^}]*)\}", RegexOptions.Singleline);
        if (!match.Success) return new();
        return Regex.Replace(match.Groups[1].Value, @"\s+", "")
                    .Split(',', StringSplitOptions.RemoveEmptyEntries).Distinct().ToList();
    }
}
