using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace BureautiqueApp.PcTools;

/// <summary>Un modèle d'image proposé au téléchargement dans ComfyUI.</summary>
public sealed record ComfyModel(string Label, string FileName, string Url, string Folder, string Size, string Page, string Tip);

/// <summary>
/// ComfyUI officiel (github.com/comfyanonymous/ComfyUI) : version « portable » Windows (Python inclus),
/// installation guidée, mise à jour, lancement et téléchargement de modèles. Tout tourne sur le PC.
/// </summary>
public static class ComfySetup
{
    public const string DefaultFolder = @"C:\IA\comfyui";
    public const string Url = "http://127.0.0.1:8188";
    public const string LaunchName = "Lancer-BlopbLauncher.bat";

    /// <summary>Modèles proposés, téléchargés depuis leurs dépôts officiels sur Hugging Face.</summary>
    public static readonly ComfyModel[] Models =
    {
        new("SDXL 1.0 (polyvalent, le plus de styles)", "sd_xl_base_1.0.safetensors",
            "https://huggingface.co/stabilityai/stable-diffusion-xl-base-1.0/resolve/main/sd_xl_base_1.0.safetensors",
            "checkpoints", "6,9 Go", "https://huggingface.co/stabilityai/stable-diffusion-xl-base-1.0",
            "Réglages conseillés : 1024×1024, 25-30 étapes, CFG 6-7."),
        new("FLUX.1 schnell (rapide, photoréaliste)", "flux1-schnell-fp8.safetensors",
            "https://huggingface.co/Comfy-Org/flux1-schnell/resolve/main/flux1-schnell-fp8.safetensors",
            "checkpoints", "17 Go", "https://huggingface.co/Comfy-Org/flux1-schnell",
            "Réglages conseillés : 4 étapes, CFG 1."),
        new("FLUX.1 dev (meilleure qualité)", "flux1-dev-fp8.safetensors",
            "https://huggingface.co/Comfy-Org/flux1-dev/resolve/main/flux1-dev-fp8.safetensors",
            "checkpoints", "17 Go", "https://huggingface.co/Comfy-Org/flux1-dev",
            "Réglages conseillés : 20-30 étapes, CFG 1. Licence non commerciale."),
    };

    /// <summary>Dossier « ComfyUI » à l'intérieur de la version portable.</summary>
    public static string CoreDir(string folder) => Path.Combine(folder, "ComfyUI");

    public static string ModelsDir(string folder) => Path.Combine(CoreDir(folder), "models");

    public static bool IsInstalled(string folder) =>
        File.Exists(Path.Combine(CoreDir(folder), "main.py")) && File.Exists(Path.Combine(folder, @"python_embeded\python.exe"));

    public static bool HasModel(string folder, ComfyModel m) => File.Exists(Path.Combine(ModelsDir(folder), m.Folder, m.FileName));

    /// <summary>Nombre de modèles (checkpoints) présents, y compris ceux ajoutés à la main.</summary>
    public static int CountCheckpoints(string folder)
    {
        try
        {
            string dir = Path.Combine(ModelsDir(folder), "checkpoints");
            return Directory.Exists(dir)
                ? Directory.EnumerateFiles(dir).Count(f => f.EndsWith(".safetensors", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".ckpt", StringComparison.OrdinalIgnoreCase))
                : 0;
        }
        catch { return 0; }
    }

    /// <summary>
    /// Installe (archive portable officielle de la dernière version, choisie selon la carte graphique)
    /// ou met à jour, dans une console visible.
    /// </summary>
    public static void InstallOrUpdate(string folder, GpuVendor.Kind gpu)
    {
        string q(string s) => "'" + s.Replace("'", "''") + "'";
        // Mot-clé cherché dans le nom de l'archive de la release (ex. ComfyUI_windows_portable_amd.7z).
        string flavor = gpu switch { GpuVendor.Kind.Amd => "amd", GpuVendor.Kind.Nvidia => "nvidia", _ => "" };
        string script = $$"""
            $ErrorActionPreference = 'Continue'
            $dir = {{q(folder)}}
            $flavor = {{q(flavor)}}
            Write-Host '=== ComfyUI (officiel) : installation / mise a jour ===' -ForegroundColor Cyan

            if (Test-Path (Join-Path $dir 'ComfyUI\main.py')) {
                Write-Host 'Deja installe : mise a jour...' -ForegroundColor Yellow
                $upd = Join-Path $dir 'update\update_comfyui.bat'
                if (Test-Path $upd) { Push-Location (Join-Path $dir 'update'); cmd /c "update_comfyui.bat < nul"; Pop-Location }
                else { Write-Host 'Script de mise a jour introuvable (update\update_comfyui.bat).' -ForegroundColor Red }
                Write-Host ''
                Write-Host '=== Termine ! Retourne dans le launcher et clique sur Lancer. ===' -ForegroundColor Green
                return
            }

            Write-Host '1/3  7-Zip (winget), pour ouvrir l archive...' -ForegroundColor Yellow
            winget install -e --id 7zip.7zip --accept-source-agreements --accept-package-agreements --disable-interactivity
            $sevenZip = @("$env:ProgramFiles\7-Zip\7z.exe", "${env:ProgramFiles(x86)}\7-Zip\7z.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
            if (-not $sevenZip) { Write-Host '7-Zip introuvable. Relance l installation depuis le launcher.' -ForegroundColor Red; exit 1 }

            Write-Host '2/3  Telechargement de la derniere version portable (GitHub officiel, 1 a 3 Go)...' -ForegroundColor Yellow
            $release = Invoke-RestMethod 'https://api.github.com/repos/comfyanonymous/ComfyUI/releases/latest' -Headers @{ 'User-Agent' = 'BlopbLauncher' }
            $assets = $release.assets | Where-Object { $_.name -like '*windows_portable*.7z' }
            $asset = $null
            if ($flavor) { $asset = $assets | Where-Object { $_.name -like "*$flavor*" } | Select-Object -First 1 }
            if (-not $asset) { $asset = $assets | Where-Object { $_.name -notlike '*amd*' -and $_.name -notlike '*intel*' } | Select-Object -First 1 }
            if (-not $asset) { Write-Host 'Archive portable introuvable dans la derniere release.' -ForegroundColor Red; exit 1 }
            Write-Host ("Version " + $release.tag_name + " : " + $asset.name)
            $archive = Join-Path $env:TEMP $asset.name
            curl.exe -L --fail -o $archive $asset.browser_download_url
            if ($LASTEXITCODE -ne 0) { Write-Host 'Telechargement echoue.' -ForegroundColor Red; exit 1 }

            Write-Host '3/3  Extraction...' -ForegroundColor Yellow
            $parent = Split-Path $dir
            $tmp = Join-Path $parent '_blopb_comfy_tmp'
            New-Item -ItemType Directory -Force -Path $tmp | Out-Null
            & $sevenZip x $archive "-o$tmp" -y | Out-Null
            $root = Get-ChildItem $tmp -Directory | Select-Object -First 1
            if (-not $root) { Write-Host 'Archive vide ou illisible.' -ForegroundColor Red; exit 1 }
            Move-Item $root.FullName $dir
            Remove-Item $tmp -Recurse -Force
            Remove-Item $archive -Force

            Write-Host ''
            Write-Host '=== Termine ! Retourne dans le launcher : telecharge un modele, puis clique sur Lancer. ===' -ForegroundColor Green
            """;
        string file = Path.Combine(Path.GetTempPath(), "blopb-comfyui-install.ps1");
        File.WriteAllText(file, script, new UTF8Encoding(true));
        Process.Start(new ProcessStartInfo(LocalAi.LocalAiLauncher.PowerShellPath, $"-NoExit -ExecutionPolicy Bypass -File \"{file}\"")
        {
            UseShellExecute = false, CreateNoWindow = false,
        })?.Dispose();
    }

    /// <summary>
    /// Écrit notre lanceur à partir de celui fourni avec la version portable (run_amd_gpu.bat, run_nvidia_gpu.bat…),
    /// pour garder ses réglages : on retire seulement la pause finale et l'ouverture du navigateur (l'interface s'affiche dans le launcher).
    /// </summary>
    public static string WriteLauncher(string folder, GpuVendor.Kind gpu)
    {
        string[] order = gpu switch
        {
            GpuVendor.Kind.Amd => new[] { "run_amd_gpu.bat", "run_nvidia_gpu.bat", "run_cpu.bat" },
            GpuVendor.Kind.Nvidia => new[] { "run_nvidia_gpu.bat", "run_amd_gpu.bat", "run_cpu.bat" },
            _ => new[] { "run_nvidia_gpu.bat", "run_amd_gpu.bat", "run_cpu.bat" },
        };
        string? source = order.Select(n => Path.Combine(folder, n)).FirstOrDefault(File.Exists);
        var lines = source != null
            ? File.ReadAllLines(source).ToList()
            : new List<string> { @".\python_embeded\python.exe -s ComfyUI\main.py --windows-standalone-build" };

        var output = new List<string> { "@echo off", "title ComfyUI", "cd /d \"%~dp0\"" };
        foreach (var raw in lines)
        {
            string line = raw.TrimEnd();
            string t = line.Trim();
            if (t.Equals("pause", StringComparison.OrdinalIgnoreCase) || t.StartsWith("@echo off", StringComparison.OrdinalIgnoreCase)) continue;
            if (line.Contains("main.py", StringComparison.OrdinalIgnoreCase) && !line.Contains("--disable-auto-launch"))
                line += " --disable-auto-launch";
            output.Add(line);
        }
        string path = Path.Combine(folder, LaunchName);
        File.WriteAllText(path, string.Join("\r\n", output) + "\r\n", Encoding.Default);
        return path;
    }

    private static readonly HttpClient s_http = CreateHttp();

    private static HttpClient CreateHttp()
    {
        var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("BlopbLauncher");
        return http;
    }

    /// <summary>
    /// Télécharge un modèle dans le bon dossier (fichier .part tant que ce n'est pas fini, pour ne jamais laisser un modèle coupé).
    /// Renvoie null si tout va bien, sinon le message d'erreur.
    /// </summary>
    public static async Task<string?> DownloadModelAsync(string folder, ComfyModel model, IProgress<(long Done, long Total)> progress, CancellationToken token)
    {
        string dir = Path.Combine(ModelsDir(folder), model.Folder);
        string final = Path.Combine(dir, model.FileName);
        string part = final + ".part";
        try
        {
            Directory.CreateDirectory(dir);
            using var response = await s_http.GetAsync(model.Url, HttpCompletionOption.ResponseHeadersRead, token);
            if ((int)response.StatusCode is 401 or 403)
                return "accès refusé : ouvre la page du modèle, connecte-toi à Hugging Face et accepte sa licence, puis réessaie.";
            response.EnsureSuccessStatusCode();
            long total = response.Content.Headers.ContentLength ?? -1;

            await using (var input = await response.Content.ReadAsStreamAsync(token))
            await using (var file = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20, useAsync: true))
            {
                var buffer = new byte[1 << 20];
                long done = 0;
                var clock = Stopwatch.StartNew();
                int read;
                while ((read = await input.ReadAsync(buffer, token)) > 0)
                {
                    await file.WriteAsync(buffer.AsMemory(0, read), token);
                    done += read;
                    if (clock.ElapsedMilliseconds > 250) { progress.Report((done, total)); clock.Restart(); }
                }
                progress.Report((done, total));
            }
            File.Move(part, final, overwrite: true);
            return null;
        }
        catch (OperationCanceledException)
        {
            TryDelete(part);
            return "téléchargement annulé.";
        }
        catch (Exception ex)
        {
            TryDelete(part);
            return ex.Message;
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
