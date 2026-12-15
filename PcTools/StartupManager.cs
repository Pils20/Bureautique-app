using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace BureautiqueApp.PcTools;

/// <summary>Un programme lancé au démarrage de Windows.</summary>
public sealed class StartupEntry
{
    public string Name { get; init; } = "";
    public string Command { get; init; } = "";
    public string Publisher { get; init; } = "";
    public string Source { get; init; } = "";   // « Registre (toi) », « Registre (tous) », « Dossier Démarrage »…
    public bool Enabled { get; set; }
    public bool AllUsers { get; init; }          // HKLM / dossier commun : il faut les droits administrateur pour le changer

    internal RegistryKey ApprovedRoot { get; init; } = Registry.CurrentUser;
    internal string ApprovedKey { get; init; } = "";
    internal string ApprovedValue { get; init; } = "";
}

/// <summary>
/// Programmes au démarrage : on lit les mêmes endroits que le Gestionnaire des tâches et on active / désactive
/// de la même façon (clés « StartupApproved »). Rien n'est supprimé : réactiver remet tout comme avant.
/// </summary>
public static class StartupManager
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Run32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    private const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    public static List<StartupEntry> List()
    {
        var list = new List<StartupEntry>();
        ReadRun(list, Registry.CurrentUser, Run, "Registre (toi)", Registry.CurrentUser, Approved + "Run", false);
        ReadRun(list, Registry.LocalMachine, Run, "Registre (tous)", Registry.LocalMachine, Approved + "Run", true);
        ReadRun(list, Registry.LocalMachine, Run32, "Registre (tous, 32 bits)", Registry.LocalMachine, Approved + "Run32", true);
        ReadFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Dossier Démarrage (toi)", Registry.CurrentUser, false);
        ReadFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), "Dossier Démarrage (tous)", Registry.LocalMachine, true);
        return list.OrderByDescending(e => e.Enabled).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static void ReadRun(List<StartupEntry> list, RegistryKey root, string path, string source, RegistryKey approvedRoot, string approvedKey, bool all)
    {
        try
        {
            using var key = root.OpenSubKey(path);
            if (key == null) return;
            foreach (var name in key.GetValueNames())
            {
                if (name.Length == 0) continue;
                string command = key.GetValue(name)?.ToString() ?? "";
                list.Add(new StartupEntry
                {
                    Name = name, Command = command, Publisher = PublisherOf(ExeOf(command)), Source = source, AllUsers = all,
                    Enabled = IsApproved(approvedRoot, approvedKey, name),
                    ApprovedRoot = approvedRoot, ApprovedKey = approvedKey, ApprovedValue = name,
                });
            }
        }
        catch { /* clé illisible : on passe */ }
    }

    private static void ReadFolder(List<StartupEntry> list, string folder, string source, RegistryKey approvedRoot, bool all)
    {
        try
        {
            if (!Directory.Exists(folder)) return;
            foreach (var file in Directory.GetFiles(folder))
            {
                string fileName = Path.GetFileName(file);
                if (fileName.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                list.Add(new StartupEntry
                {
                    Name = Path.GetFileNameWithoutExtension(file), Command = file, Publisher = PublisherOf(file), Source = source, AllUsers = all,
                    Enabled = IsApproved(approvedRoot, Approved + "StartupFolder", fileName),
                    ApprovedRoot = approvedRoot, ApprovedKey = Approved + "StartupFolder", ApprovedValue = fileName,
                });
            }
        }
        catch { }
    }

    /// <summary>Premier octet de la valeur StartupApproved : pair = activé, impair = désactivé (absente = activé).</summary>
    private static bool IsApproved(RegistryKey root, string key, string value)
    {
        try
        {
            using var k = root.OpenSubKey(key);
            return k?.GetValue(value) is not byte[] data || data.Length == 0 || (data[0] & 1) == 0;
        }
        catch { return true; }
    }

    /// <summary>Active / désactive comme le Gestionnaire des tâches. Lève UnauthorizedAccessException sans droits admin.</summary>
    public static void SetEnabled(StartupEntry entry, bool enabled)
    {
        using var key = entry.ApprovedRoot.CreateSubKey(entry.ApprovedKey, true)
                        ?? throw new UnauthorizedAccessException();
        var data = new byte[12];
        data[0] = (byte)(enabled ? 0x02 : 0x03);
        if (!enabled) BitConverter.GetBytes(DateTime.Now.ToFileTime()).CopyTo(data, 4);
        key.SetValue(entry.ApprovedValue, data, RegistryValueKind.Binary);
        entry.Enabled = enabled;
    }

    /// <summary>Chemin de l'exe dans une ligne de commande (« "C:\...\app.exe" --minimized » → C:\...\app.exe).</summary>
    public static string ExeOf(string command)
    {
        command = Environment.ExpandEnvironmentVariables(command.Trim());
        if (command.StartsWith('"'))
        {
            int end = command.IndexOf('"', 1);
            return end > 1 ? command[1..end] : command.Trim('"');
        }
        int exe = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exe > 0 ? command[..(exe + 4)] : command.Split(' ')[0];
    }

    private static string PublisherOf(string file)
    {
        try { return File.Exists(file) ? FileVersionInfo.GetVersionInfo(file).CompanyName?.Trim() ?? "" : ""; }
        catch { return ""; }
    }
}
