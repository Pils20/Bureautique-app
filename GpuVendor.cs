using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;

namespace BureautiqueApp;

/// <summary>
/// Quelle marque de carte graphique a ce PC ? Lu une fois au démarrage (identifiant PCI du fabricant).
/// Sert à choisir le bon pilote pour la saturation (AMD ou NVIDIA) et pour les capteurs.
/// Les réglages de base (gamma, contraste, luminosité, RVB) passent par Windows et marchent partout.
/// </summary>
public static class GpuVendor
{
    public enum Kind { Unknown, Amd, Nvidia, Intel }

    private static Kind? s_current;

    public static Kind Current => s_current ??= Detect();

    private static bool s_hybrid;

    /// <summary>
    /// Deux puces de marques différentes (ex. portable NVIDIA + AMD ou Intel intégrée).
    /// Sur ces PC, changer la fréquence de l'écran au démarrage peut figer l'affichage de l'appli.
    /// (Le PC fixe Ryzen + Radeon = deux puces AMD : pas concerné.)
    /// </summary>
    public static bool IsHybrid
    {
        get { _ = Current; return s_hybrid; }
    }

    public static string Name => Current switch
    {
        Kind.Amd => "AMD",
        Kind.Nvidia => "NVIDIA",
        Kind.Intel => "Intel",
        _ => "",
    };

    private static Kind Detect()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT Name, PNPDeviceID FROM Win32_VideoController");
            var cards = searcher.Get().Cast<ManagementObject>()
                .Select(o => (Name: o["Name"]?.ToString() ?? "", Id: o["PNPDeviceID"]?.ToString() ?? ""))
                .ToList();
            var kinds = cards.Select(c => FromPciId(c.Id)).Where(k => k != Kind.Unknown).ToList();
            s_hybrid = kinds.Distinct().Count() >= 2;
            // Une carte dédiée NVIDIA ou AMD passe avant le graphique intégré (Intel, ou l'iGPU du Ryzen).
            if (kinds.Contains(Kind.Nvidia)) return Kind.Nvidia;
            var amdDedicated = cards.FirstOrDefault(c => FromPciId(c.Id) == Kind.Amd &&
                                                         System.Text.RegularExpressions.Regex.IsMatch(c.Name, @"\bRX\b|Radeon Pro|XT\b"));
            if (amdDedicated.Name != null && amdDedicated.Name.Length > 0) return Kind.Amd;
            if (kinds.Contains(Kind.Amd)) return Kind.Amd;
            if (kinds.Contains(Kind.Intel)) return Kind.Intel;
        }
        catch
        {
        }
        return Kind.Unknown;
    }

    public static Kind FromPciId(string pnp)
    {
        string id = pnp.ToUpperInvariant();
        if (id.Contains("VEN_10DE")) return Kind.Nvidia;
        if (id.Contains("VEN_1002") || id.Contains("VEN_1022")) return Kind.Amd;
        if (id.Contains("VEN_8086")) return Kind.Intel;
        return Kind.Unknown;
    }

    // ----- Saturation : le bon pilote selon la carte -----

    // Portables à deux puces (ex. NVIDIA + AMD intégrée) : l'écran intégré est souvent branché sur l'autre puce.
    // On essaie donc le pilote principal, puis l'autre, et on retient celui qui pilote chaque écran.
    private static readonly System.Collections.Generic.Dictionary<string, Kind> s_driverFor = new();

    private static Kind DriverFor(string device)
    {
        if (s_driverFor.TryGetValue(device, out var k)) return k;
        var order = Current == Kind.Nvidia ? new[] { Kind.Nvidia, Kind.Amd } : new[] { Kind.Amd, Kind.Nvidia };
        foreach (var kind in order)
        {
            bool ok = kind == Kind.Nvidia ? NvidiaColor.Supports(device) : SafeAmdSupports(device);
            if (ok) return s_driverFor[device] = kind;
        }
        return s_driverFor[device] = Kind.Unknown;
    }

    private static bool SafeAmdSupports(string device)
    {
        try { return AmdColor.Supports(device); } catch { return false; } // pas de pilote AMD sur ce PC
    }

    public static bool SaturationSupported(string device) => DriverFor(device) != Kind.Unknown;

    public static bool SetSaturation(string device, int value) => DriverFor(device) switch
    {
        Kind.Nvidia => NvidiaColor.SetSaturation(device, value),
        Kind.Amd => AmdColor.SetSaturation(device, value),
        _ => false,
    };

    /// <summary>Pilote qui gère la saturation de cet écran (pour les messages), ou Unknown.</summary>
    public static Kind SaturationDriver(string device) => DriverFor(device);
}

/// <summary>
/// Saturation sur les cartes NVIDIA : la « vibrance numérique » du panneau NVIDIA, via la bibliothèque NVAPI
/// livrée avec le pilote (nvapi64.dll). NVIDIA ne sait qu'augmenter la saturation : en dessous de 100 %, on reste à 100 %.
/// </summary>
public static class NvidiaColor
{
    // Identifiants des fonctions NVAPI (les mêmes que ceux utilisés par les outils de vibrance connus).
    private const uint IdInitialize = 0x0150E828;
    private const uint IdGetAssociatedDisplay = 0x35C29134;
    private const uint IdGetDvcInfo = 0x4085DE45;
    private const uint IdSetDvcLevel = 0x172409B4;

    [StructLayout(LayoutKind.Sequential)]
    private struct DvcInfo
    {
        public uint Version;
        public int CurrentLevel, MinLevel, MaxLevel;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int InitializeFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Ansi)] private delegate int GetAssociatedDisplayFn(string displayName, out IntPtr handle);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int GetDvcInfoFn(IntPtr display, int outputId, ref DvcInfo info);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SetDvcLevelFn(IntPtr display, int outputId, int level);

    [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr QueryInterface(uint id);

    private static bool s_initialized, s_ok;
    private static GetAssociatedDisplayFn? s_getDisplay;
    private static GetDvcInfoFn? s_getInfo;
    private static SetDvcLevelFn? s_setLevel;

    private static bool Init()
    {
        if (s_initialized) return s_ok;
        s_initialized = true;
        try
        {
            var init = Get<InitializeFn>(IdInitialize);
            s_getDisplay = Get<GetAssociatedDisplayFn>(IdGetAssociatedDisplay);
            s_getInfo = Get<GetDvcInfoFn>(IdGetDvcInfo);
            s_setLevel = Get<SetDvcLevelFn>(IdSetDvcLevel);
            s_ok = init != null && s_getDisplay != null && s_getInfo != null && s_setLevel != null && init() == 0;
        }
        catch
        {
            s_ok = false; // pas de pilote NVIDIA
        }
        return s_ok;
    }

    private static T? Get<T>(uint id) where T : Delegate
    {
        IntPtr p = QueryInterface(id);
        return p == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer<T>(p);
    }

    private static bool TryInfo(string device, out IntPtr display, out DvcInfo info)
    {
        display = IntPtr.Zero;
        info = new DvcInfo { Version = (uint)(Marshal.SizeOf<DvcInfo>() | (1 << 16)) };
        if (!Init()) return false;
        if (s_getDisplay!(device, out display) != 0) return false;
        return s_getInfo!(display, 0, ref info) == 0 && info.MaxLevel > info.MinLevel;
    }

    public static bool Supports(string device)
    {
        try { return TryInfo(device, out _, out _); } catch { return false; }
    }

    /// <param name="value">0 à 200 (100 = normal), comme pour AMD.</param>
    public static bool SetSaturation(string device, int value)
    {
        try
        {
            if (!TryInfo(device, out var display, out var info)) return false;
            // 100 % → niveau de base du pilote ; 200 % → maximum.
            double t = Math.Clamp((value - 100) / 100.0, 0, 1);
            int level = info.MinLevel + (int)Math.Round(t * (info.MaxLevel - info.MinLevel));
            return s_setLevel!(display, 0, level) == 0;
        }
        catch
        {
            return false;
        }
    }
}

/// <summary>
/// Capteurs des cartes NVIDIA via NVML (nvml.dll, livrée avec le pilote) : température, charge, puissance, fréquences, ventilateur.
/// Renvoie le même type de mesure que les capteurs AMD, pour que tout le reste de l'appli marche pareil.
/// </summary>
internal sealed class NvidiaSensors
{
    private const string Dll = "nvml.dll";

    [StructLayout(LayoutKind.Sequential)]
    private struct Utilization { public uint Gpu, Memory; }

    [DllImport(Dll)] private static extern int nvmlInit_v2();
    [DllImport(Dll)] private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
    [DllImport(Dll)] private static extern int nvmlDeviceGetTemperature(IntPtr device, int sensor, out uint temp);
    [DllImport(Dll)] private static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out Utilization util);
    [DllImport(Dll)] private static extern int nvmlDeviceGetPowerUsage(IntPtr device, out uint milliwatts);
    [DllImport(Dll)] private static extern int nvmlDeviceGetClockInfo(IntPtr device, int type, out uint mhz);
    [DllImport(Dll)] private static extern int nvmlDeviceGetFanSpeed(IntPtr device, out uint percent);

    private static readonly AmdReading Empty = new(null, null, null, null, null, null, null, null, null, null);
    private IntPtr _device;
    private bool _initialized, _ok;

    public AmdReading Read()
    {
        if (!_initialized)
        {
            _initialized = true;
            try { _ok = nvmlInit_v2() == 0 && nvmlDeviceGetHandleByIndex_v2(0, out _device) == 0; }
            catch { _ok = false; }
        }
        if (!_ok) return Empty;
        try
        {
            double? temp = nvmlDeviceGetTemperature(_device, 0, out uint t) == 0 ? t : null;
            double? load = nvmlDeviceGetUtilizationRates(_device, out var u) == 0 ? u.Gpu : null;
            double? power = nvmlDeviceGetPowerUsage(_device, out uint mw) == 0 ? mw / 1000.0 : null;
            double? gfx = nvmlDeviceGetClockInfo(_device, 0, out uint g) == 0 ? g : null;
            double? mem = nvmlDeviceGetClockInfo(_device, 2, out uint m) == 0 ? m : null;
            double? fan = nvmlDeviceGetFanSpeed(_device, out uint f) == 0 ? f : null;
            return new AmdReading(temp, null, null, load, power, gfx, mem, null, fan, null);
        }
        catch
        {
            _ok = false;
            return Empty;
        }
    }
}
