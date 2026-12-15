using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace BureautiqueApp.PcTools;

public sealed record AppUpdate(string Name, string Id, string Current, string Available);

/// <summary>
/// Mises à jour des logiciels avec winget (le gestionnaire de paquets de Windows).
/// winget affiche un tableau dont les titres changent selon la langue : on repère les colonnes
/// grâce à la ligne de tirets sous les titres, pas grâce aux mots.
/// </summary>
public static class AppUpdates
{
    public static async Task<(List<AppUpdate> Updates, string? Error)> ListAsync()
    {
        var (code, output) = await RunAsync("upgrade --include-unknown --accept-source-agreements --disable-interactivity");
        if (code == -1) return (new(), "winget n'est pas installé (Microsoft Store → « Programme d'installation d'application »).");
        return (Parse(output), null);
    }

    /// <summary>Met à jour un logiciel (ou tout, avec id = null). Certains demanderont une autorisation Windows.</summary>
    public static async Task<bool> UpgradeAsync(string? id)
    {
        string args = id == null
            ? "upgrade --all --include-unknown --silent --accept-source-agreements --accept-package-agreements --disable-interactivity"
            : $"upgrade --id \"{id}\" -e --silent --accept-source-agreements --accept-package-agreements --disable-interactivity";
        var (code, _) = await RunAsync(args);
        return code == 0;
    }

    internal static List<AppUpdate> Parse(string output)
    {
        var result = new List<AppUpdate>();
        // winget efface sa barre de progression avec « \r » : on garde ce qui suit le dernier \r de chaque ligne.
        var lines = output.Replace("\r\n", "\n").Split('\n').Select(l => l.Contains('\r') ? l[(l.LastIndexOf('\r') + 1)..] : l).ToList();
        int dash = lines.FindIndex(l => l.Trim().Length > 10 && l.Trim().All(c => c == '-'));
        if (dash < 1) return result;
        string header = lines[dash - 1];

        // Début de chaque colonne = début de chaque mot du titre.
        var starts = new List<int>();
        for (int i = 0; i < header.Length; i++)
            if (header[i] != ' ' && (i == 0 || header[i - 1] == ' ')) starts.Add(i);
        if (starts.Count < 4) return result;

        string Cell(string line, int col)
        {
            int a = starts[col];
            int b = col + 1 < starts.Count ? starts[col + 1] : line.Length;
            if (a >= line.Length) return "";
            return line[a..Math.Min(b, line.Length)].Trim();
        }

        for (int i = dash + 1; i < lines.Count; i++)
        {
            string line = lines[i];
            if (line.Trim().Length == 0) break;                    // fin du tableau (puis « x mises à niveau disponibles »)
            if (line.Length < starts[3]) continue;
            var update = new AppUpdate(Cell(line, 0), Cell(line, 1), Cell(line, 2), Cell(line, 3));
            if (update.Id.Length > 0 && update.Available.Length > 0) result.Add(update);
        }
        return result;
    }

    private static async Task<(int Code, string Output)> RunAsync(string args)
    {
        try
        {
            var psi = new ProcessStartInfo("winget", args)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
            };
            using var process = Process.Start(psi);
            if (process == null) return (-1, "");
            string output = await process.StandardOutput.ReadToEndAsync();
            await process.WaitForExitAsync();
            return (process.ExitCode, output);
        }
        catch (System.ComponentModel.Win32Exception) { return (-1, ""); }
    }
}
