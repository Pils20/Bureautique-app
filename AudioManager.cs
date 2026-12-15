using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

namespace BureautiqueApp;

/// <summary>Une sortie audio (casque, enceintes, écran HDMI…).</summary>
public sealed record AudioDevice(string Id, string Name, bool IsDefault);

/// <summary>Le son d'une appli (Deezer, Chrome, Discord…). Une appli peut avoir plusieurs « sessions ».</summary>
public sealed record AppVolume(string Key, string Name, float Volume, bool Muted);

/// <summary>
/// Gère le son de Windows avec les mêmes fonctions que le mélangeur de volume :
/// volume général, muet, volume de chaque appli, choix de la sortie audio.
/// Tout passe par l'API audio officielle de Windows (Core Audio).
/// </summary>
public static class AudioManager
{
    private static readonly Guid EventContext = Guid.NewGuid();
    private static readonly Dictionary<int, string> AppNames = new();

    // ---------------- Sorties audio ----------------

    public static List<AudioDevice> GetOutputDevices() => GetDevices(EDataFlow.Render);

    /// <summary>Micros (entrées audio) actifs.</summary>
    public static List<AudioDevice> GetInputDevices() => GetDevices(EDataFlow.Capture);

    private static List<AudioDevice> GetDevices(EDataFlow flow)
    {
        var result = new List<AudioDevice>();
        var enumerator = CreateEnumerator();
        try
        {
            string? defaultId = null;
            if (enumerator.GetDefaultAudioEndpoint(flow, ERole.Multimedia, out var def) == 0)
            {
                def.GetId(out defaultId);
                Marshal.ReleaseComObject(def);
            }

            enumerator.EnumAudioEndpoints(flow, DEVICE_STATE_ACTIVE, out var collection);
            collection.GetCount(out int count);
            for (int i = 0; i < count; i++)
            {
                collection.Item(i, out var device);
                try
                {
                    device.GetId(out string id);
                    result.Add(new AudioDevice(id, FriendlyName(device) ?? (flow == EDataFlow.Capture ? "Micro" : "Sortie audio"), id == defaultId));
                }
                finally
                {
                    Marshal.ReleaseComObject(device);
                }
            }
            Marshal.ReleaseComObject(collection);
        }
        catch
        {
            // pas de carte son ?
        }
        finally
        {
            Marshal.ReleaseComObject(enumerator);
        }
        return result;
    }

    /// <summary>Change la sortie par défaut de Windows (comme le menu du son de la barre des tâches).</summary>
    public static bool SetDefaultDevice(string id)
    {
        try
        {
            var policy = (IPolicyConfig)new PolicyConfigClient();
            try
            {
                policy.SetDefaultEndpoint(id, ERole.Console);
                policy.SetDefaultEndpoint(id, ERole.Multimedia);
                policy.SetDefaultEndpoint(id, ERole.Communications);
            }
            finally
            {
                Marshal.ReleaseComObject(policy);
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    // ---------------- Volume général ----------------

    public static (float Volume, bool Muted)? GetMaster()
    {
        return WithEndpointVolume(v =>
        {
            v.GetMasterVolumeLevelScalar(out float level);
            v.GetMute(out bool muted);
            return ((float, bool)?)(level, muted);
        });
    }

    public static void SetMaster(float volume)
    {
        WithEndpointVolume(v =>
        {
            var ctx = EventContext;
            v.SetMasterVolumeLevelScalar(Math.Clamp(volume, 0f, 1f), ref ctx);
            if (volume > 0) v.SetMute(false, ref ctx);
            return true;
        });
    }

    public static void SetMasterMute(bool muted)
    {
        WithEndpointVolume(v =>
        {
            var ctx = EventContext;
            v.SetMute(muted, ref ctx);
            return true;
        });
    }

    // ---------------- Micro ----------------

    public static (float Volume, bool Muted)? GetMic() => WithEndpointVolume(v =>
    {
        v.GetMasterVolumeLevelScalar(out float level);
        v.GetMute(out bool muted);
        return ((float, bool)?)(level, muted);
    }, EDataFlow.Capture);

    public static void SetMicMute(bool muted) => WithEndpointVolume(v =>
    {
        var ctx = EventContext;
        v.SetMute(muted, ref ctx);
        return true;
    }, EDataFlow.Capture);

    public static void SetMicVolume(float volume) => WithEndpointVolume(v =>
    {
        var ctx = EventContext;
        v.SetMasterVolumeLevelScalar(Math.Clamp(volume, 0f, 1f), ref ctx);
        return true;
    }, EDataFlow.Capture);

    // ---------------- Volume par appli ----------------

    /// <summary>Les applis qui ont du son ouvert en ce moment (sur la sortie par défaut).</summary>
    public static List<AppVolume> GetApps()
    {
        var apps = new Dictionary<string, AppVolume>();
        ForEachSession((key, name, volume) =>
        {
            volume.GetMasterVolume(out float level);
            volume.GetMute(out bool muted);
            // Plusieurs sessions pour une même appli (Chrome…) : on n'en garde qu'une ligne.
            if (!apps.ContainsKey(key)) apps[key] = new AppVolume(key, name, level, muted);
        });
        return apps.Values
            .OrderByDescending(a => a.Name.Contains("Deezer", StringComparison.OrdinalIgnoreCase))
            .ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public static void SetAppVolume(string key, float level)
    {
        var ctx = EventContext;
        ForEachSession((k, _, volume) =>
        {
            if (k != key) return;
            volume.SetMasterVolume(Math.Clamp(level, 0f, 1f), ref ctx);
            if (level > 0) volume.SetMute(false, ref ctx);
        });
    }

    public static void SetAppMute(string key, bool muted)
    {
        var ctx = EventContext;
        ForEachSession((k, _, volume) =>
        {
            if (k == key) volume.SetMute(muted, ref ctx);
        });
    }

    private static void ForEachSession(Action<string, string, ISimpleAudioVolume> action)
    {
        var enumerator = CreateEnumerator();
        try
        {
            if (enumerator.GetDefaultAudioEndpoint(EDataFlow.Render, ERole.Multimedia, out var device) != 0) return;
            try
            {
                var iid = typeof(IAudioSessionManager2).GUID;
                device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out object o);
                var manager = (IAudioSessionManager2)o;
                manager.GetSessionEnumerator(out var sessions);
                sessions.GetCount(out int count);
                for (int i = 0; i < count; i++)
                {
                    sessions.GetSession(i, out var control);
                    try
                    {
                        control.GetState(out int state);
                        if (state == 2) continue;                         // session expirée
                        if (control.IsSystemSoundsSession() == 0)         // S_OK = sons de Windows
                        {
                            action("system", "Sons de Windows", (ISimpleAudioVolume)control);
                            continue;
                        }
                        control.GetProcessId(out uint pid);
                        if (pid == 0) continue;
                        string name = AppName((int)pid, out string key);
                        action(key, name, (ISimpleAudioVolume)control);
                    }
                    catch
                    {
                        // l'appli vient de se fermer
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(control);
                    }
                }
                Marshal.ReleaseComObject(sessions);
                Marshal.ReleaseComObject(manager);
            }
            finally
            {
                Marshal.ReleaseComObject(device);
            }
        }
        catch
        {
            // pas de carte son
        }
        finally
        {
            Marshal.ReleaseComObject(enumerator);
        }
    }

    /// <summary>Nom lisible d'une appli (« Deezer », « Google Chrome »…) ; la clé = nom du programme.</summary>
    private static string AppName(int pid, out string key)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            key = process.ProcessName.ToLowerInvariant();
            if (AppNames.TryGetValue(pid, out var cached)) return cached;
            string name = process.ProcessName;
            try
            {
                string? description = process.MainModule?.FileVersionInfo.FileDescription;
                if (!string.IsNullOrWhiteSpace(description) && description.Length <= 40) name = description.Trim();
            }
            catch
            {
                // appli lancée en admin : on garde le nom du programme
            }
            if (name.Length > 0) name = char.ToUpper(name[0]) + name[1..];
            AppNames[pid] = name;
            return name;
        }
        catch
        {
            key = "pid" + pid;
            return "Appli " + pid;
        }
    }

    // ---------------- Outils ----------------

    private static T? WithEndpointVolume<T>(Func<IAudioEndpointVolume, T> action, EDataFlow flow = EDataFlow.Render)
    {
        var enumerator = CreateEnumerator();
        try
        {
            if (enumerator.GetDefaultAudioEndpoint(flow, ERole.Multimedia, out var device) != 0) return default;
            try
            {
                var iid = typeof(IAudioEndpointVolume).GUID;
                device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out object o);
                var volume = (IAudioEndpointVolume)o;
                try
                {
                    return action(volume);
                }
                finally
                {
                    Marshal.ReleaseComObject(volume);
                }
            }
            finally
            {
                Marshal.ReleaseComObject(device);
            }
        }
        catch
        {
            return default;
        }
        finally
        {
            Marshal.ReleaseComObject(enumerator);
        }
    }

    private static IMMDeviceEnumerator CreateEnumerator() => (IMMDeviceEnumerator)new MMDeviceEnumerator();

    private static string? FriendlyName(IMMDevice device)
    {
        device.OpenPropertyStore(STGM_READ, out var store);
        try
        {
            var key = new PROPERTYKEY { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 };
            store.GetValue(ref key, out var value);
            try
            {
                return value.vt == VT_LPWSTR ? Marshal.PtrToStringUni(value.pointer) : null;
            }
            finally
            {
                PropVariantClear(ref value);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(store);
        }
    }

    // ---------------- Définitions COM (API Core Audio de Windows) ----------------

    private const int DEVICE_STATE_ACTIVE = 1;
    private const int CLSCTX_ALL = 23;
    private const int STGM_READ = 0;
    private const short VT_LPWSTR = 31;

    private enum EDataFlow { Render = 0, Capture = 1, All = 2 }
    private enum ERole { Console = 0, Multimedia = 1, Communications = 2 }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROPERTYKEY
    {
        public Guid fmtid;
        public int pid;
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PROPVARIANT
    {
        [FieldOffset(0)] public short vt;
        [FieldOffset(8)] public IntPtr pointer;
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PROPVARIANT value);

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator { }

    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
    private class PolicyConfigClient { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(EDataFlow dataFlow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        void GetCount(out int count);
        void Item(int index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        void Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
        void OpenPropertyStore(int access, out IPropertyStore properties);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetState(out int state);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        void GetCount(out int count);
        void GetAt(int index, out PROPERTYKEY key);
        void GetValue(ref PROPERTYKEY key, out PROPVARIANT value);
        void SetValue(ref PROPERTYKEY key, ref PROPVARIANT value);
        void Commit();
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        void RegisterControlChangeNotify(IntPtr notify);
        void UnregisterControlChangeNotify(IntPtr notify);
        void GetChannelCount(out int count);
        void SetMasterVolumeLevel(float levelDb, ref Guid context);
        void SetMasterVolumeLevelScalar(float level, ref Guid context);
        void GetMasterVolumeLevel(out float levelDb);
        void GetMasterVolumeLevelScalar(out float level);
        void SetChannelVolumeLevel(int channel, float levelDb, ref Guid context);
        void SetChannelVolumeLevelScalar(int channel, float level, ref Guid context);
        void GetChannelVolumeLevel(int channel, out float levelDb);
        void GetChannelVolumeLevelScalar(int channel, out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        void GetAudioSessionControl(IntPtr sessionGuid, int flags, out IntPtr control);
        void GetSimpleAudioVolume(IntPtr sessionGuid, int flags, out IntPtr volume);
        void GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        void GetCount(out int count);
        void GetSession(int index, out IAudioSessionControl2 session);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        // IAudioSessionControl
        void GetState(out int state);
        void GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        void SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid context);
        void GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
        void SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid context);
        void GetGroupingParam(out Guid group);
        void SetGroupingParam(ref Guid group, ref Guid context);
        void RegisterAudioSessionNotification(IntPtr client);
        void UnregisterAudioSessionNotification(IntPtr client);
        // IAudioSessionControl2
        void GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetProcessId(out uint pid);
        [PreserveSig] int IsSystemSoundsSession();
        void SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool optOut);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6F4D2D7A1C6A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume
    {
        void SetMasterVolume(float level, ref Guid context);
        void GetMasterVolume(out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    /// <summary>Interface non documentée mais stable depuis Windows 7 (utilisée par EarTrumpet, SoundSwitch…).</summary>
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat(string id, IntPtr format);
        [PreserveSig] int GetDeviceFormat(string id, int defaultFormat, IntPtr format);
        [PreserveSig] int ResetDeviceFormat(string id);
        [PreserveSig] int SetDeviceFormat(string id, IntPtr endpointFormat, IntPtr mixFormat);
        [PreserveSig] int GetProcessingPeriod(string id, int defaultPeriod, IntPtr defPeriod, IntPtr minPeriod);
        [PreserveSig] int SetProcessingPeriod(string id, IntPtr period);
        [PreserveSig] int GetShareMode(string id, IntPtr mode);
        [PreserveSig] int SetShareMode(string id, IntPtr mode);
        [PreserveSig] int GetPropertyValue(string id, IntPtr key, IntPtr value);
        [PreserveSig] int SetPropertyValue(string id, IntPtr key, IntPtr value);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, ERole role);
        [PreserveSig] int SetEndpointVisibility(string id, int visible);
    }
}
