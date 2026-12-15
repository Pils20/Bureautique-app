using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace BureautiqueApp;

/// <summary>
/// Installe la mise à jour trouvée par UpdateChecker, sans rien recompiler :
///  1. télécharge la release GitHub (zip de l'exe) dans le dossier temporaire et la décompresse ;
///  2. lance un petit script PowerShell caché, puis ferme l'appli ;
///  3. le script attend la fermeture, remplace les fichiers et relance l'appli (« --updated »).
/// Si la copie échoue, l'ancienne version est relancée (« --update-failed »).
/// </summary>
public static class UpdateInstaller
{
    private const string PackagedExe = "BureautiqueApp.exe";   // nom de l'exe dans le zip

    /// <summary>Vrai si le bouton peut installer directement (exe publié + version prête sur GitHub).</summary>
    public static bool CanInstall =>
        !UpdateChecker.IsDevBuild && UpdateChecker.State == UpdateState.Available && UpdateChecker.DownloadUrl != null;

    /// <summary>Télécharge et prépare la mise à jour, puis appelle <paramref name="quit"/> pour fermer l'appli.</summary>
    public static async Task InstallAsync(Action quit)
    {
        if (!CanInstall) return;
        string url = UpdateChecker.DownloadUrl!;
        string? exe = Environment.ProcessPath;
        string dir = AppContext.BaseDirectory.TrimEnd('\\', '/');
        string work = Path.Combine(Path.GetTempPath(), "BlopbLauncher-update");
        string newDir = Path.Combine(work, "new");

        try
        {
            if (exe == null) throw new UpdateException("emplacement de l'appli inconnu");
            if (!CanWrite(dir)) throw new UpdateException("le dossier de l'appli est protégé, déplace-la (ex. sur le Bureau)");

            UpdateChecker.Set(UpdateState.Installing, "Téléchargement…");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);
            string zip = Path.Combine(work, "update.zip");
            await DownloadAsync(url, zip);

            UpdateChecker.Set(UpdateState.Installing, "Préparation…");
            await Task.Run(() => ZipFile.ExtractToDirectory(zip, newDir));
            File.Delete(zip);
            if (!File.Exists(Path.Combine(newDir, PackagedExe))) throw new UpdateException("le fichier téléchargé est incomplet");

            // Nouveautés affichées sur l'accueil après le redémarrage.
            try { File.WriteAllLines(Path.Combine(AppConfig.Folder, "nouveautes.txt"), UpdateChecker.Changes); } catch { }

            string script = Path.Combine(work, "installer.ps1");
            File.WriteAllText(script, BuildScript(Environment.ProcessId, newDir, dir, exe, work), new UTF8Encoding(true));
            Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{script}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
            });

            UpdateChecker.Set(UpdateState.Installing, "Redémarrage…");
            await Task.Delay(400);   // le temps d'afficher « Redémarrage… »
            quit();
        }
        catch (Exception e)
        {
            string why = e switch
            {
                UpdateException u => u.Message,
                HttpRequestException or TaskCanceledException => "téléchargement interrompu",
                IOException or UnauthorizedAccessException or InvalidDataException => "fichiers illisibles ou disque plein",
                _ => e.Message,
            };
            UpdateChecker.Set(UpdateState.Error, $"Mise à jour impossible : {why}");
        }
    }

    private sealed class UpdateException(string message) : Exception(message);

    private static bool CanWrite(string dir)
    {
        try
        {
            using (File.Create(Path.Combine(dir, ".blopb-test"), 1, FileOptions.DeleteOnClose)) { }
            return true;
        }
        catch { return false; }
    }

    /// <summary>Téléchargement avec le pourcentage affiché sous le statut.</summary>
    private static async Task DownloadAsync(string url, string path)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("BlopbLauncher");
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        long total = response.Content.Headers.ContentLength ?? UpdateChecker.DownloadSize;

        await using var input = await response.Content.ReadAsStreamAsync();
        await using var output = File.Create(path);
        var buffer = new byte[81920];
        long done = 0;
        int lastPercent = -1;
        int read;
        while ((read = await input.ReadAsync(buffer)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read));
            done += read;
            if (total <= 0) continue;
            int percent = (int)(done * 100 / total);
            if (percent == lastPercent) continue;
            lastPercent = percent;
            UpdateChecker.Set(UpdateState.Installing, $"Téléchargement… {percent} %");
        }
    }

    private static string Quote(string s) => "'" + s.Replace("'", "''") + "'";

    /// <summary>Script lancé après la fermeture de l'appli : remplace les fichiers puis relance.</summary>
    internal static string BuildScript(int pid, string newDir, string dir, string exe, string work) => $$"""
        $new  = {{Quote(newDir)}}
        $dir  = {{Quote(dir)}}
        $exe  = {{Quote(exe)}}
        $log  = {{Quote(Path.Combine(work, "installer.log"))}}

        # 1. Attendre que BlopbLauncher soit vraiment fermé.
        Wait-Process -Id {{pid}} -Timeout 30 -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 500

        # 2. Remplacer les fichiers (plusieurs essais si un fichier est encore verrouillé).
        $ok = $false
        for ($i = 0; $i -lt 15 -and -not $ok; $i++) {
            robocopy $new $dir /E /XF '{{PackagedExe}}' /R:2 /W:1 /NP /NFL /NDL /NJH /NJS | Out-Null
            if ($LASTEXITCODE -lt 8) {
                try {
                    Copy-Item -LiteralPath (Join-Path $new '{{PackagedExe}}') -Destination $exe -Force -ErrorAction Stop
                    $ok = $true
                } catch { $_ | Out-File -LiteralPath $log -Append }
            } else { "robocopy : code $LASTEXITCODE" | Out-File -LiteralPath $log -Append }
            if (-not $ok) { Start-Sleep -Seconds 1 }
        }

        # 3. Relancer l'appli (la nouvelle version, ou l'ancienne si la copie a échoué).
        $arguments = if ($ok) { '--restart --updated' } else { '--restart --update-failed' }
        Start-Process -FilePath $exe -ArgumentList $arguments -WorkingDirectory $dir
        if ($ok) { Remove-Item -LiteralPath $new -Recurse -Force -ErrorAction SilentlyContinue }
        """;
}
