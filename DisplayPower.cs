using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Microsoft.Win32;

namespace BureautiqueApp;

/// <summary>
/// Prévient quand l'écran s'éteint / se rallume, et quand le PC part en veille / en sort.
/// Sur un PC portable à deux cartes graphiques, continuer à dessiner (animations, widgets, overlay) pendant que l'écran
/// est éteint ou que le pilote graphique se réveille peut faire planter le pilote : Chrome et les autres applis restent
/// alors figés. AppController s'en sert pour tout mettre en pause pendant ce temps-là.
/// </summary>
public static class DisplayPower
{
    /// <summary>true = écran allumé (ou sortie de veille), false = écran éteint (ou mise en veille).</summary>
    public static event Action<bool>? Changed;

    public static bool ScreenOn { get; private set; } = true;

    private static HwndSource? s_source;
    private static IntPtr s_notify;
    private static Guid s_displayState = new("6FE69556-704A-47A0-8F24-C28D936FDA47");   // GUID_CONSOLE_DISPLAY_STATE

    public static void Start()
    {
        if (s_source != null) return;
        try
        {
            // Petite fenêtre invisible, seulement pour recevoir les messages d'alimentation de Windows.
            var parameters = new HwndSourceParameters("BlopbDisplayWatch") { Width = 0, Height = 0, WindowStyle = 0, ParentWindow = new IntPtr(-3) };
            s_source = new HwndSource(parameters);
            s_source.AddHook(Hook);
            s_notify = RegisterPowerSettingNotification(s_source.Handle, ref s_displayState, 0);
        }
        catch { }
        SystemEvents.PowerModeChanged += (_, e) =>
        {
            if (e.Mode == PowerModes.Suspend) Set(false);
            else if (e.Mode == PowerModes.Resume) Set(true);
        };
    }

    private static void Set(bool on)
    {
        if (on == ScreenOn) return;
        ScreenOn = on;
        Changed?.Invoke(on);
    }

    private const int WM_POWERBROADCAST = 0x0218, PBT_POWERSETTINGCHANGE = 0x8013;

    private static IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_POWERBROADCAST && wParam.ToInt32() == PBT_POWERSETTINGCHANGE && lParam != IntPtr.Zero)
        {
            var setting = Marshal.PtrToStructure<POWERBROADCAST_SETTING>(lParam);
            if (setting.PowerSetting == s_displayState)
            {
                // 0 = éteint, 1 = allumé, 2 = assombri (encore visible : on continue).
                Set(setting.Data != 0);
            }
        }
        return IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POWERBROADCAST_SETTING
    {
        public Guid PowerSetting;
        public uint DataLength;
        public byte Data;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr RegisterPowerSettingNotification(IntPtr hRecipient, ref Guid powerSettingGuid, int flags);
}
