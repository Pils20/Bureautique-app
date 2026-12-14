using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace BureautiqueApp;

/// <summary>Un cœur du processeur : charge (%) et fréquence relative (% de la fréquence de base).</summary>
public sealed record CoreReading(int Index, double Load, double? PerformancePercent);

/// <summary>Valeurs du pilote AMD (null = non fournie par la carte).</summary>
public sealed record AmdReading(
    double? Edge, double? Hotspot, double? MemoryTemp, double? Activity, double? Power,
    double? GfxClock, double? MemClock, double? FanRpm, double? FanPercent, double? GfxVoltage);

/// <summary>Une mesure du PC. null = information indisponible.</summary>
public sealed record SystemSnapshot(
    double? CpuPercent,
    double? CpuPerformancePercent,
    IReadOnlyList<CoreReading> Cores,
    IReadOnlyDictionary<string, double> ThermalZones,
    double? GpuPercent,
    AmdReading Amd,
    double? VramUsedGb,
    double RamUsedGb,
    double RamTotalGb,
    double? CommittedGb,
    double? CommitLimitGb,
    double? CacheGb,
    double? DiskActivityPercent,
    double? DiskReadMBs,
    double? DiskWriteMBs,
    CpuTemperatures CpuTemps)
{
    /// <summary>Température du processeur : HWiNFO si lancé, sinon le capteur de la carte mère (s'il existe).</summary>
    public double? CpuTemperature => CpuTemps.Main ?? (ThermalZones.Count > 0 ? ThermalZones.Values.Max() : null);

    public double? GpuTemperature => Amd.Edge;
    public double? GpuHotspot => Amd.Hotspot;
    public double? GpuPower => Amd.Power;
}

/// <summary>
/// Lit l'état du PC, sans pilote spécial (donc sans souci d'anti-triche) :
/// - CPU (global et par cœur), charge GPU, VRAM, disque, mémoire : compteurs de performance de Windows ;
/// - températures / horloges / ventilateur du GPU : bibliothèque du pilote AMD (ADL) ;
/// - capteurs thermiques ACPI de la carte mère quand Windows en expose.
/// La température interne du Ryzen n'est pas lisible sans pilote noyau (ce que les anti-triches bloquent).
/// </summary>
public sealed class SystemMonitor : IDisposable
{
    private const uint PDH_FMT_DOUBLE = 0x200;
    private const uint PDH_MORE_DATA = 0x800007D2;

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQuery(string? dataSource, IntPtr userData, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr userData, out IntPtr counter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint bufferSize, out uint itemCount, IntPtr buffer);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr query);

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX status);

    private IntPtr _query;
    private readonly Dictionary<string, IntPtr> _counters = new();
    private readonly AmdSensors _amd = new();
    private readonly NvidiaSensors _nvidia = new();

    private static readonly Dictionary<string, string> CounterPaths = new()
    {
        ["cpu"] = @"\Processor Information(_Total)\% Processor Utility",
        ["cpuPerf"] = @"\Processor Information(_Total)\% Processor Performance",
        ["coreLoad"] = @"\Processor Information(*)\% Processor Utility",
        ["corePerf"] = @"\Processor Information(*)\% Processor Performance",
        ["gpu"] = @"\GPU Engine(*engtype_3D)\Utilization Percentage",
        ["vram"] = @"\GPU Adapter Memory(*)\Dedicated Usage",
        ["diskIdle"] = @"\PhysicalDisk(_Total)\% Idle Time",
        ["diskRead"] = @"\PhysicalDisk(_Total)\Disk Read Bytes/sec",
        ["diskWrite"] = @"\PhysicalDisk(_Total)\Disk Write Bytes/sec",
        ["committed"] = @"\Memory\Committed Bytes",
        ["commitLimit"] = @"\Memory\Commit Limit",
        ["cache"] = @"\Memory\Cache Bytes",
        ["thermal"] = @"\Thermal Zone Information(*)\Temperature",
    };

    /// <summary>Compteurs utiles à l'overlay en jeu (version légère, moins de travail pour Windows).</summary>
    private static readonly string[] LightCounters = { "cpu", "gpu", "vram" };

    /// <param name="light">Vrai = seulement CPU / GPU / VRAM (pour l'overlay), faux = tout (pour l'accueil).</param>
    public SystemMonitor(bool light = false)
    {
        if (PdhOpenQuery(null, IntPtr.Zero, out _query) != 0) return;
        foreach (var (key, path) in CounterPaths)
        {
            if (light && Array.IndexOf(LightCounters, key) < 0) continue;
            if (PdhAddEnglishCounter(_query, path, IntPtr.Zero, out var counter) == 0)
                _counters[key] = counter;
        }
        PdhCollectQueryData(_query); // 1re mesure : sert de référence
    }

    private readonly object _readLock = new();

    /// <summary>
    /// Même mesure, mais en arrière-plan : les compteurs Windows et les pilotes peuvent mettre plusieurs dizaines
    /// de ms à répondre, ce qui donnait de petits à-coups à l'interface (jusqu'à 240 images/s).
    /// </summary>
    public System.Threading.Tasks.Task<SystemSnapshot> ReadAsync() => System.Threading.Tasks.Task.Run(Read);

    public SystemSnapshot Read()
    {
        lock (_readLock) return ReadCore();
    }

    private SystemSnapshot ReadCore()
    {
        bool ok = _query != IntPtr.Zero && PdhCollectQueryData(_query) == 0;
        Dictionary<string, double> Get(string key) => ok && _counters.TryGetValue(key, out var c) ? ReadArray(c) : new();
        double? First(string key) { var d = Get(key); return d.Count > 0 ? d.Values.First() : null; }

        double? cpu = First("cpu") is { } c ? Math.Clamp(c, 0, 100) : null;
        double? cpuPerf = First("cpuPerf");

        // Par cœur : instances « 0,0 », « 0,1 »… (on ignore les totaux).
        var loads = Get("coreLoad");
        var perfs = Get("corePerf");
        var cores = loads.Where(kv => Regex.IsMatch(kv.Key, @"^\d+,\d+$"))
            .Select(kv =>
            {
                int index = int.Parse(kv.Key.Split(',')[1]);
                return new CoreReading(index, Math.Clamp(kv.Value, 0, 100), perfs.TryGetValue(kv.Key, out var p) ? p : null);
            })
            .OrderBy(r => r.Index)
            .ToList();

        // Charge GPU : moteurs 3D additionnés par carte, on garde la carte la plus chargée (pas l'iGPU du Ryzen).
        var byAdapter = Get("gpu").GroupBy(kv => AdapterKey(kv.Key)).Select(g => g.Sum(kv => kv.Value)).ToList();
        double? gpu = byAdapter.Count > 0 ? Math.Clamp(byAdapter.Max(), 0, 100) : null;
        var vramValues = Get("vram");
        double? vram = vramValues.Count > 0 ? vramValues.Values.Max() / 1073741824.0 : null;

        var amd = GpuVendor.Current == GpuVendor.Kind.Nvidia ? _nvidia.Read() : _amd.Read();
        if (amd.Activity is { } activity) gpu = activity; // plus précis

        double? diskActivity = First("diskIdle") is { } idle ? Math.Clamp(100 - idle, 0, 100) : null;
        double? diskRead = First("diskRead") / 1048576;
        double? diskWrite = First("diskWrite") / 1048576;
        double? committed = First("committed") / 1073741824.0;
        double? commitLimit = First("commitLimit") / 1073741824.0;
        double? cache = First("cache") / 1073741824.0;

        // Zones thermiques ACPI (en kelvins) → °C ; on ignore les valeurs absurdes.
        var thermal = Get("thermal")
            .Select(kv => (Name: kv.Key, C: kv.Value - 273.15))
            .Where(t => t.C > 5 && t.C < 120)
            .ToDictionary(t => t.Name, t => t.C);

        var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        GlobalMemoryStatusEx(ref mem);
        double total = mem.ullTotalPhys / 1073741824.0;
        double used = (mem.ullTotalPhys - mem.ullAvailPhys) / 1073741824.0;

        return new SystemSnapshot(cpu, cpuPerf, cores, thermal, gpu, amd, vram, used, total,
                                  committed, commitLimit, cache, diskActivity, diskRead, diskWrite, HwInfoReader.ReadCpu());
    }

    /// <summary>« pid_1234_luid_0x0000_0x0000ABCD_phys_0_eng_0_engtype_3D » → « luid_0x0000_0x0000ABCD ».</summary>
    private static string AdapterKey(string instance)
    {
        int i = instance.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
        if (i < 0) return instance;
        int end = instance.IndexOf("_phys", i, StringComparison.OrdinalIgnoreCase);
        return end < 0 ? instance[i..] : instance[i..end];
    }

    private static Dictionary<string, double> ReadArray(IntPtr counter)
    {
        var result = new Dictionary<string, double>();
        if (counter == IntPtr.Zero) return result;

        uint size = 0;
        uint status = PdhGetFormattedCounterArray(counter, PDH_FMT_DOUBLE, ref size, out _, IntPtr.Zero);
        if (status != PDH_MORE_DATA || size == 0) return result;

        IntPtr buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArray(counter, PDH_FMT_DOUBLE, ref size, out uint count, buffer) != 0) return result;
            // Chaque élément (64 bits) : pointeur vers le nom (8) + statut (4 + 4) + valeur double (8) = 24 octets.
            const int itemSize = 24;
            for (int i = 0; i < count; i++)
            {
                IntPtr item = buffer + i * itemSize;
                string name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(item)) ?? i.ToString();
                int itemStatus = Marshal.ReadInt32(item, 8);
                double value = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item, 16));
                if (itemStatus == 0 || itemStatus == 1)
                    result[name] = result.TryGetValue(name, out var v) ? v + value : value;
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
        return result;
    }

    public void Dispose()
    {
        // Attend qu'une mesure en arrière-plan soit finie avant de fermer les compteurs.
        lock (_readLock)
        {
            if (_query != IntPtr.Zero) PdhCloseQuery(_query);
            _query = IntPtr.Zero;
        }
    }
}

/// <summary>Capteurs de la carte AMD (fonction « PMLog » du pilote, comme le panneau de mesures d'Adrenalin).</summary>
internal sealed class AmdSensors
{
    private const string Dll = "atiadlxx.dll";
    private const int ADL_OK = 0;
    // Numéros des capteurs (adl_defines.h du SDK AMD).
    private const int GfxClock = 1, MemClock = 2, Edge = 8, MemTemp = 9, FanRpm = 14, FanPercent = 15,
                      Activity = 19, GfxVoltage = 21, AsicPower = 23, Hotspot = 27, BoardPower = 73;
    private const int AdapterInfoSize = 1572, AdapterIndexOffset = 4, AdapterNameOffset = 280;
    private const int PmLogSize = 4 + 256 * 8;

    private static readonly AmdReading Empty = new(null, null, null, null, null, null, null, null, null, null);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate IntPtr AdlMalloc(int size);

    private static readonly AdlMalloc Malloc = size => Marshal.AllocCoTaskMem(size);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL2_Main_Control_Create(AdlMalloc callback, int enumConnectedAdapters, out IntPtr context);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL2_Adapter_NumberOfAdapters_Get(IntPtr context, out int count);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL2_Adapter_AdapterInfo_Get(IntPtr context, IntPtr info, int size);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL2_New_QueryPMLogData_Get(IntPtr context, int adapterIndex, IntPtr output);

    private IntPtr _context;
    private int _adapter = -1;
    private bool _initialized;
    private readonly IntPtr _buffer = Marshal.AllocHGlobal(PmLogSize);

    public AmdReading Read()
    {
        Init();
        if (_adapter < 0) return Empty;
        try
        {
            Marshal.WriteInt32(_buffer, PmLogSize);
            if (ADL2_New_QueryPMLogData_Get(_context, _adapter, _buffer) != ADL_OK) return Empty;
            double? voltage = Sensor(GfxVoltage) is { } mv ? mv / 1000 : null;
            return new AmdReading(Sensor(Edge), Sensor(Hotspot), Sensor(MemTemp), Sensor(Activity),
                                  Sensor(BoardPower) ?? Sensor(AsicPower), Sensor(GfxClock), Sensor(MemClock),
                                  Sensor(FanRpm), Sensor(FanPercent), voltage);
        }
        catch
        {
            _adapter = -1;
            return Empty;
        }
    }

    private double? Sensor(int index)
    {
        int offset = 4 + index * 8;
        bool supported = Marshal.ReadInt32(_buffer, offset) != 0;
        int value = Marshal.ReadInt32(_buffer, offset + 4);
        return supported ? value : null;
    }

    private void Init()
    {
        if (_initialized) return;
        _initialized = true;
        try
        {
            if (ADL2_Main_Control_Create(Malloc, 1, out _context) != ADL_OK) return;
            if (ADL2_Adapter_NumberOfAdapters_Get(_context, out int count) != ADL_OK || count <= 0) return;

            IntPtr infos = Marshal.AllocHGlobal(count * AdapterInfoSize);
            try
            {
                Marshal.Copy(new byte[count * AdapterInfoSize], 0, infos, count * AdapterInfoSize);
                if (ADL2_Adapter_AdapterInfo_Get(_context, infos, count * AdapterInfoSize) != ADL_OK) return;

                var candidates = new List<(int Index, string Name)>();
                for (int i = 0; i < count; i++)
                {
                    IntPtr info = infos + i * AdapterInfoSize;
                    candidates.Add((Marshal.ReadInt32(info, AdapterIndexOffset), Marshal.PtrToStringAnsi(info + AdapterNameOffset) ?? ""));
                }
                // On préfère la carte « RX » (la 7800 XT) à la puce graphique intégrée du Ryzen.
                foreach (var (index, _) in candidates.OrderByDescending(c => c.Name.Contains("RX", StringComparison.OrdinalIgnoreCase)))
                {
                    Marshal.WriteInt32(_buffer, PmLogSize);
                    if (ADL2_New_QueryPMLogData_Get(_context, index, _buffer) == ADL_OK && Sensor(Edge) != null)
                    {
                        _adapter = index;
                        break;
                    }
                }
            }
            finally
            {
                Marshal.FreeHGlobal(infos);
            }
        }
        catch
        {
            // Pas de pilote AMD.
        }
    }
}
