using System;
using System.Collections.Generic;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Text;

namespace BureautiqueApp;

/// <summary>Températures du processeur lues chez HWiNFO (Tctl/Tdie, chaque CCD, SoC…).</summary>
public sealed record CpuTemperatures(double? Main, IReadOnlyList<(string Label, double Value)> All)
{
    public static readonly CpuTemperatures None = new(null, Array.Empty<(string, double)>());
}

/// <summary>
/// Lit les capteurs publiés par HWiNFO dans sa « mémoire partagée ».
/// L'appli elle-même n'installe aucun pilote : c'est HWiNFO (outil réputé, gratuit) qui lit le processeur,
/// on ne fait que recopier ses valeurs. Si HWiNFO n'est pas lancé, on renvoie simplement « rien ».
/// </summary>
public static class HwInfoReader
{
    private const string MapName = "Global\\HWiNFO_SENS_SM2";
    private const uint Signature = 0x53695748; // « HWiS »

    private static MemoryMappedFile? _map;
    private static DateTime _nextTry = DateTime.MinValue;

    /// <summary>Vrai si HWiNFO tourne avec la mémoire partagée activée.</summary>
    public static bool Available { get; private set; }

    public static CpuTemperatures ReadCpu()
    {
        if (_map == null)
        {
            if (DateTime.Now < _nextTry) return CpuTemperatures.None;
            _nextTry = DateTime.Now.AddSeconds(5);
            try { _map = MemoryMappedFile.OpenExisting(MapName, MemoryMappedFileRights.Read); }
            catch { Available = false; return CpuTemperatures.None; }
        }

        try
        {
            using var view = _map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            if (view.ReadUInt32(0) != Signature) throw new InvalidOperationException("HWiNFO arrêté");

            long sensorOffset = view.ReadUInt32(20);
            long sensorSize = view.ReadUInt32(24);
            int sensorCount = (int)view.ReadUInt32(28);
            long readingOffset = view.ReadUInt32(32);
            long readingSize = view.ReadUInt32(36);
            int readingCount = (int)view.ReadUInt32(40);

            var sensors = new string[sensorCount];
            for (int i = 0; i < sensorCount; i++)
                sensors[i] = ReadString(view, sensorOffset + i * sensorSize + 8, 128);

            var temps = new List<(string, double)>();
            double? main = null;
            for (int i = 0; i < readingCount; i++)
            {
                long r = readingOffset + i * readingSize;
                if (view.ReadUInt32(r) != 1) continue; // 1 = température
                int sensor = (int)view.ReadUInt32(r + 4);
                if (sensor < 0 || sensor >= sensorCount) continue;
                string sensorName = sensors[sensor];
                if (!sensorName.StartsWith("CPU", StringComparison.OrdinalIgnoreCase)) continue; // capteurs du processeur

                string label = ReadString(view, r + 140, 128);          // nom choisi dans HWiNFO
                if (label.Length == 0) label = ReadString(view, r + 12, 128);
                double value = view.ReadDouble(r + 284);
                if (value <= 0 || value > 125) continue;
                temps.Add((label, value));
                if (main == null && (label.Contains("Tctl", StringComparison.OrdinalIgnoreCase) || label.Contains("Tdie", StringComparison.OrdinalIgnoreCase)))
                    main = value;
            }
            Available = true;
            main ??= temps.Count > 0 ? temps.Max(t => t.Item2) : null;
            // pas de doublons de nom (HWiNFO liste parfois la même valeur sous 2 capteurs)
            var distinct = temps.GroupBy(t => t.Item1).Select(g => g.First()).ToList();
            return new CpuTemperatures(main, distinct);
        }
        catch
        {
            // HWiNFO fermé ou mémoire partagée coupée (limite de 12 h de la version gratuite)
            _map?.Dispose();
            _map = null;
            Available = false;
            return CpuTemperatures.None;
        }
    }

    /// <summary>Chemin de HWiNFO64 s'il est installé (null sinon).</summary>
    /// <summary>Chemin choisi à la main (version portable de HWiNFO, sans installation).</summary>
    public static string CustomPath { get; set; } = "";

    /// <summary>Lance HWiNFO s'il n'est pas déjà ouvert (il demande l'accord administrateur).</summary>
    public static bool Launch()
    {
        string? exe = FindExe();
        if (exe == null) return false;
        if (System.Diagnostics.Process.GetProcessesByName("HWiNFO64").Length > 0) return true;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = true, WindowStyle = System.Diagnostics.ProcessWindowStyle.Minimized });
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static string? FindExe()
    {
        if (CustomPath.Length > 0 && System.IO.File.Exists(CustomPath)) return CustomPath;
        foreach (var root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
        {
            foreach (var name in new[] { "HWiNFO64\\HWiNFO64.EXE", "HWiNFO64\\HWiNFO64.exe", "HWiNFO\\HWiNFO64.exe" })
            {
                string path = System.IO.Path.Combine(root, name);
                if (System.IO.File.Exists(path)) return path;
            }
        }
        return null;
    }

    private static string ReadString(MemoryMappedViewAccessor view, long offset, int length)
    {
        var bytes = new byte[length];
        view.ReadArray(offset, bytes, 0, length);
        int end = Array.IndexOf(bytes, (byte)0);
        return Encoding.Latin1.GetString(bytes, 0, end < 0 ? length : end).Trim();
    }
}
