using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace BureautiqueApp;

/// <summary>
/// Le nom et les caractéristiques des composants, lus une fois au démarrage (WMI + registre de Windows).
/// L'alimentation ne peut pas être détectée : elle n'est pas reliée à Windows (sauf rares modèles « connectés »).
/// </summary>
public sealed class HardwareInfo
{
    public string Cpu { get; private set; } = "Processeur";
    public string CpuDetail { get; private set; } = "";
    public int CpuBaseMhz { get; private set; }

    public string Gpu { get; private set; } = "Carte graphique";
    public string GpuDetail { get; private set; } = "";
    public double GpuVramGb { get; private set; } = 16;

    public string Ram { get; private set; } = "Mémoire vive";
    public string RamDetail { get; private set; } = "";
    public string RamType { get; private set; } = "";   // DDR5, DDR4…
    public double RamTotalGb { get; private set; }
    public int RamSpeed { get; private set; }           // MT/s

    public string Disk { get; private set; } = "SSD";
    public string DiskDetail { get; private set; } = "";

    /// <summary>À lancer en arrière-plan : WMI peut prendre une seconde.</summary>
    public static HardwareInfo Detect()
    {
        var info = new HardwareInfo();
        Try(info.DetectCpu);
        Try(info.DetectGpu);
        Try(info.DetectRam);
        HardwareDrawings.SetLabels(info);
        Try(info.DetectDisk);
        return info;
    }

    private static void Try(Action action)
    {
        try { action(); } catch { /* on garde les valeurs par défaut */ }
    }

    private static IEnumerable<ManagementBaseObject> Query(string wql)
    {
        using var searcher = new ManagementObjectSearcher(wql);
        return searcher.Get().Cast<ManagementBaseObject>().ToList();
    }

    private void DetectCpu()
    {
        var cpu = Query("SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed FROM Win32_Processor").First();
        string name = (cpu["Name"]?.ToString() ?? "").Trim();
        name = Regex.Replace(name, @"\s+\d+-Core Processor\s*$", "", RegexOptions.IgnoreCase);
        name = Regex.Replace(name, @"\s*(with Radeon Graphics|Processor)\s*$", "", RegexOptions.IgnoreCase);
        Cpu = name.Length > 0 ? name : Cpu;

        int cores = Convert.ToInt32(cpu["NumberOfCores"]);
        int threads = Convert.ToInt32(cpu["NumberOfLogicalProcessors"]);
        CpuBaseMhz = Convert.ToInt32(cpu["MaxClockSpeed"]);
        string ghz = (CpuBaseMhz / 1000.0).ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("fr-FR"));
        CpuDetail = $"{cores} cœurs · {threads} threads · {ghz} GHz";
    }

    private void DetectGpu()
    {
        var cards = Query("SELECT Name, AdapterRAM FROM Win32_VideoController").ToList();
        var names = cards.Select(v => v["Name"]?.ToString() ?? "").ToList();
        // La « vraie » carte (RX, GeForce, Arc) plutôt que la puce graphique intégrée du Ryzen.
        string? best = names.FirstOrDefault(n => Regex.IsMatch(n, @"\bRX\b|GeForce|RTX|GTX|Arc", RegexOptions.IgnoreCase))
                       ?? names.FirstOrDefault(n => !n.Contains("Basic", StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(best)) Gpu = best.Replace("AMD ", "AMD ").Trim();

        // Quantité de mémoire vidéo : dans le registre du pilote (WMI la plafonne à 4 Go).
        bool vramFound = false;
        using var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
        if (cls != null)
        {
            foreach (string sub in cls.GetSubKeyNames().Where(s => s.Length == 4))
            {
                using var key = cls.OpenSubKey(sub);
                if (key?.GetValue("DriverDesc") is not string desc || desc != best) continue;
                // Selon le pilote (AMD, NVIDIA, Intel), la taille est rangée en QWORD, DWORD ou binaire.
                long bytes = key.GetValue("HardwareInformation.qwMemorySize") switch
                {
                    long l => l,
                    byte[] b when b.Length >= 8 => BitConverter.ToInt64(b, 0),
                    _ => 0,
                };
                if (bytes <= 0)
                    bytes = key.GetValue("HardwareInformation.MemorySize") switch
                    {
                        int i => (uint)i,
                        long l => l,
                        byte[] b when b.Length >= 8 => BitConverter.ToInt64(b, 0),
                        byte[] b when b.Length >= 4 => BitConverter.ToUInt32(b, 0),
                        _ => 0,
                    };
                if (bytes > 0)
                {
                    GpuVramGb = Math.Round(bytes / 1024.0 / 1024 / 1024);
                    vramFound = true;
                    break;
                }
            }
        }
        // Dernier recours (WMI, plafonné à 4 Go) puis valeur prudente : jamais 16 Go inventés sur un autre PC.
        if (GpuVramGb <= 0 || !vramFound)
        {
            var card = cards.FirstOrDefault(c => (c["Name"]?.ToString() ?? "") == best);
            double wmi = card?["AdapterRAM"] is object ram ? Convert.ToDouble(ram) / 1073741824.0 : 0;
            GpuVramGb = wmi >= 0.5 ? Math.Round(wmi) : 4;
        }
        GpuDetail = $"{GpuVramGb:0} Go de mémoire vidéo";
    }

    private void DetectRam()
    {
        var sticks = Query("SELECT Capacity, ConfiguredClockSpeed, Speed, Manufacturer, PartNumber, SMBIOSMemoryType FROM Win32_PhysicalMemory").ToList();
        if (sticks.Count == 0) return;

        double totalGb = sticks.Sum(s => Convert.ToDouble(s["Capacity"])) / 1024 / 1024 / 1024;
        double eachGb = Convert.ToDouble(sticks[0]["Capacity"]) / 1024 / 1024 / 1024;
        int speed = Convert.ToInt32(sticks[0]["ConfiguredClockSpeed"] ?? sticks[0]["Speed"] ?? 0);
        int type = Convert.ToInt32(sticks[0]["SMBIOSMemoryType"] ?? 0);
        string ddr = type switch { 34 => "DDR5", 26 => "DDR4", 24 => "DDR3", _ => "" };

        string maker = (sticks[0]["Manufacturer"]?.ToString() ?? "").Trim();
        string part = (sticks[0]["PartNumber"]?.ToString() ?? "").Trim();
        // Les barrettes Crucial sont fabriquées par Micron : on affiche la marque qu'on voit sur la boîte.
        if (maker.Contains("Micron", StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(part, "^C[PT]"))
            maker = "Crucial";
        else if (maker.Length == 0 || Regex.IsMatch(maker, @"^[0-9A-F]+$")) maker = "";

        Ram = $"{(maker.Length > 0 ? maker + " " : "")}{totalGb:0} Go {ddr}".Trim();
        RamType = ddr;
        RamTotalGb = totalGb;
        RamSpeed = speed;
        RamDetail = $"{sticks.Count} × {eachGb:0} Go{(speed > 0 ? $" · {speed} MT/s" : "")}";
    }

    private void DetectDisk()
    {
        var disks = Query("SELECT Model, Size, Index FROM Win32_DiskDrive").ToList();
        if (disks.Count == 0) return;
        var disk = disks.FirstOrDefault(d => Convert.ToInt32(d["Index"]) == 0) ?? disks[0];

        string model = (disk["Model"]?.ToString() ?? "").Trim();
        double sizeTb = Convert.ToDouble(disk["Size"] ?? 0) / 1e12;

        // Références Crucial : CT2000P310SSD8 → « Crucial P310 ».
        var crucial = Regex.Match(model, @"^CT\d+([A-Z]+\d+[A-Z]?)SSD", RegexOptions.IgnoreCase);
        Disk = crucial.Success ? $"Crucial {crucial.Groups[1].Value.ToUpper()}" : model.Length > 0 ? model : Disk;
        string size = sizeTb >= 1 ? $"{sizeTb:0.#} To" : $"{sizeTb * 1000:0} Go";
        DiskDetail = $"SSD · {size}";
    }
}
