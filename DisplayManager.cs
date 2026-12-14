using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using static BureautiqueApp.Native;

namespace BureautiqueApp;

public record MonitorInfo(string DeviceName, string Description, bool IsPrimary)
{
    public override string ToString() =>
        $"{(IsPrimary ? "★ " : "")}{Description}  [{DeviceName.Replace(@"\\.\", "")}]";
}

public readonly record struct DisplayMode(int Width, int Height, int Frequency);

/// <summary>Lit et change la résolution / fréquence (Hz) des écrans.</summary>
public static class DisplayManager
{
    public static List<MonitorInfo> GetMonitors()
    {
        var list = new List<MonitorInfo>();
        for (uint i = 0; ; i++)
        {
            var adapter = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            if (!EnumDisplayDevices(null, i, ref adapter, 0)) break;
            if ((adapter.StateFlags & DISPLAY_DEVICE_ATTACHED_TO_DESKTOP) == 0) continue;

            // 2e appel : récupère le nom de l'écran branché sur cette sortie.
            string description = adapter.DeviceString;
            var monitor = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            if (EnumDisplayDevices(adapter.DeviceName, 0, ref monitor, 0) && !string.IsNullOrWhiteSpace(monitor.DeviceString))
                description = $"{monitor.DeviceString} – {adapter.DeviceString}";

            bool primary = (adapter.StateFlags & DISPLAY_DEVICE_PRIMARY_DEVICE) != 0;
            list.Add(new MonitorInfo(adapter.DeviceName, description, primary));
        }
        return list.OrderByDescending(m => m.IsPrimary).ToList();
    }

    private static DEVMODE NewDevMode() => new() { dmSize = (short)Marshal.SizeOf<DEVMODE>() };

    public static DisplayMode? GetCurrentMode(string device)
    {
        var dm = NewDevMode();
        if (!EnumDisplaySettings(device, ENUM_CURRENT_SETTINGS, ref dm)) return null;
        return new DisplayMode(dm.dmPelsWidth, dm.dmPelsHeight, dm.dmDisplayFrequency);
    }

    /// <summary>Tous les modes que l'écran accepte vraiment (rien d'inventé → pas de risque d'écran noir).</summary>
    public static List<DisplayMode> GetModes(string device)
    {
        var modes = new HashSet<DisplayMode>();
        var dm = NewDevMode();
        for (int i = 0; EnumDisplaySettings(device, i, ref dm); i++)
        {
            if (dm.dmBitsPerPel == 32)
                modes.Add(new DisplayMode(dm.dmPelsWidth, dm.dmPelsHeight, dm.dmDisplayFrequency));
            dm = NewDevMode();
        }
        return modes.OrderByDescending(m => m.Width * m.Height)
                    .ThenByDescending(m => m.Frequency)
                    .ToList();
    }

    /// <summary>Applique le mode SANS l'enregistrer : si on ne confirme pas, on revient en arrière.</summary>
    public static (bool Ok, string Message) ApplyTemporary(string device, DisplayMode mode)
    {
        var dm = BuildDevMode(device, mode);
        int test = ChangeDisplaySettingsEx(device, ref dm, IntPtr.Zero, CDS_TEST, IntPtr.Zero);
        if (test != DISP_CHANGE_SUCCESSFUL) return (false, Describe(test));

        int result = ChangeDisplaySettingsEx(device, ref dm, IntPtr.Zero, 0, IntPtr.Zero);
        return (result == DISP_CHANGE_SUCCESSFUL, Describe(result));
    }

    /// <summary>Enregistre définitivement le mode (il restera après un redémarrage).</summary>
    public static bool Commit(string device, DisplayMode mode)
    {
        var dm = BuildDevMode(device, mode);
        return ChangeDisplaySettingsEx(device, ref dm, IntPtr.Zero, CDS_UPDATEREGISTRY, IntPtr.Zero) == DISP_CHANGE_SUCCESSFUL;
    }

    /// <summary>Revient au dernier mode enregistré.</summary>
    public static void Revert(string device) =>
        ChangeDisplaySettingsEx(device, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);

    private static DEVMODE BuildDevMode(string device, DisplayMode mode)
    {
        var dm = NewDevMode();
        EnumDisplaySettings(device, ENUM_CURRENT_SETTINGS, ref dm);
        dm.dmPelsWidth = mode.Width;
        dm.dmPelsHeight = mode.Height;
        dm.dmDisplayFrequency = mode.Frequency;
        dm.dmFields = DM_PELSWIDTH | DM_PELSHEIGHT | DM_DISPLAYFREQUENCY;
        return dm;
    }

    private static string Describe(int code) => code switch
    {
        0 => "OK",
        1 => "Un redémarrage est nécessaire.",
        -1 => "Le pilote graphique a refusé ce mode.",
        -2 => "Ce mode n'est pas supporté par l'écran.",
        -3 => "Impossible d'enregistrer le réglage.",
        -4 => "Paramètres invalides.",
        -5 => "Paramètres invalides.",
        _ => $"Erreur Windows ({code})."
    };
}
