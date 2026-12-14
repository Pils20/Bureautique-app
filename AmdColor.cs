using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace BureautiqueApp;

/// <summary>
/// Saturation des couleurs sur carte AMD, via la bibliothèque du pilote (atiadlxx.dll).
/// C'est le même réglage que « Saturation » dans AMD Adrenalin (0 à 200, 100 = normal).
/// Si le pilote AMD n'est pas là, tout est simplement désactivé.
/// </summary>
internal static class AmdColor
{
    private const string Dll = "atiadlxx.dll";
    private const int ADL_OK = 0;
    private const int ADL_DISPLAY_COLOR_SATURATION = 4;

    // Tailles / positions des champs dans les structures C d'AMD (en octets).
    private const int AdapterInfoSize = 1572;
    private const int AdapterIndexOffset = 4;
    private const int AdapterDisplayNameOffset = 536;
    private const int DisplayInfoSize = 552;
    private const int DisplayLogicalIndexOffset = 0;
    private const int DisplayLogicalAdapterOffset = 8;
    private const int DisplayInfoValueOffset = 548;
    private const int DISPLAY_CONNECTED_AND_MAPPED = 0x3;

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate IntPtr AdlMalloc(int size);

    // Gardé en champ statique pour que le ramasse-miettes ne le supprime pas.
    private static readonly AdlMalloc Malloc = size => Marshal.AllocCoTaskMem(size);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL_Main_Control_Create(AdlMalloc callback, int enumConnectedAdapters);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL_Adapter_NumberOfAdapters_Get(out int count);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL_Adapter_AdapterInfo_Get(IntPtr info, int size);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL_Display_DisplayInfo_Get(int adapterIndex, out int count, out IntPtr info, int forceDetect);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL_Display_Color_Get(int adapterIndex, int displayIndex, int colorType,
        out int current, out int defaultValue, out int min, out int max, out int step);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL_Display_Color_Set(int adapterIndex, int displayIndex, int colorType, int value);

    private static bool _initialized;
    private static readonly Dictionary<string, (int Adapter, int Display)> Targets = new(StringComparer.OrdinalIgnoreCase);

    public static bool IsAvailable
    {
        get { Init(); return Targets.Count > 0; }
    }

    public static bool Supports(string device)
    {
        Init();
        return Targets.ContainsKey(device);
    }

    public static bool SetSaturation(string device, int value)
    {
        Init();
        if (!Targets.TryGetValue(device, out var t)) return false;
        try
        {
            return ADL_Display_Color_Set(t.Adapter, t.Display, ADL_DISPLAY_COLOR_SATURATION, Math.Clamp(value, 0, 200)) == ADL_OK;
        }
        catch
        {
            return false;
        }
    }

    private static void Init()
    {
        if (_initialized) return;
        _initialized = true;

        try
        {
            if (ADL_Main_Control_Create(Malloc, 1) != ADL_OK) return;
            if (ADL_Adapter_NumberOfAdapters_Get(out int count) != ADL_OK || count <= 0) return;

            IntPtr buffer = Marshal.AllocHGlobal(count * AdapterInfoSize);
            try
            {
                // On remplit le tampon de zéros avant de le donner au pilote.
                Marshal.Copy(new byte[count * AdapterInfoSize], 0, buffer, count * AdapterInfoSize);
                if (ADL_Adapter_AdapterInfo_Get(buffer, count * AdapterInfoSize) != ADL_OK) return;

                for (int i = 0; i < count; i++)
                {
                    IntPtr info = buffer + i * AdapterInfoSize;
                    int adapterIndex = Marshal.ReadInt32(info, AdapterIndexOffset);
                    string name = Marshal.PtrToStringAnsi(info + AdapterDisplayNameOffset) ?? "";
                    if (name.Length == 0 || Targets.ContainsKey(name)) continue;

                    int display = FindDisplay(adapterIndex);
                    if (display >= 0) Targets[name] = (adapterIndex, display);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        catch
        {
            // Pas de carte AMD / pilote trop ancien : la saturation sera juste indisponible.
        }
    }

    /// <summary>Trouve l'écran branché sur cette sortie AMD et vérifie qu'on peut régler sa saturation.</summary>
    private static int FindDisplay(int adapterIndex)
    {
        if (ADL_Display_DisplayInfo_Get(adapterIndex, out int count, out IntPtr list, 0) == ADL_OK && list != IntPtr.Zero)
        {
            try
            {
                for (int i = 0; i < count; i++)
                {
                    IntPtr d = list + i * DisplayInfoSize;
                    int logicalIndex = Marshal.ReadInt32(d, DisplayLogicalIndexOffset);
                    int logicalAdapter = Marshal.ReadInt32(d, DisplayLogicalAdapterOffset);
                    int value = Marshal.ReadInt32(d, DisplayInfoValueOffset);

                    if (logicalAdapter == adapterIndex
                        && (value & DISPLAY_CONNECTED_AND_MAPPED) == DISPLAY_CONNECTED_AND_MAPPED
                        && CanReadSaturation(adapterIndex, logicalIndex))
                        return logicalIndex;
                }
            }
            finally
            {
                Marshal.FreeCoTaskMem(list);
            }
        }
        return -1;
    }

    private static bool CanReadSaturation(int adapter, int display) =>
        ADL_Display_Color_Get(adapter, display, ADL_DISPLAY_COLOR_SATURATION, out _, out _, out _, out _, out _) == ADL_OK;
}
