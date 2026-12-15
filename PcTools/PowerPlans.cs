using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace BureautiqueApp.PcTools;

public sealed record PowerPlan(Guid Id, string Name, bool Active);

/// <summary>
/// Plans d'alimentation de Windows (comme « Options d'alimentation »), lus et changés directement
/// par l'API de Windows : pas de texte à décoder, pas de droits administrateur nécessaires.
/// </summary>
public static class PowerPlans
{
    public static readonly Guid HighPerformance = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
    public static readonly Guid Ultimate = new("e9a42b02-d5df-448d-aa00-03f14749eb61");

    public static List<PowerPlan> List()
    {
        var list = new List<PowerPlan>();
        Guid active = Active();
        for (uint i = 0; ; i++)
        {
            var buffer = new byte[16];
            uint size = 16;
            if (PowerEnumerate(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 16 /* ACCESS_SCHEME */, i, buffer, ref size) != 0) break;
            var id = new Guid(buffer);
            list.Add(new PowerPlan(id, NameOf(id), id == active));
        }
        return list;
    }

    public static Guid Active()
    {
        if (PowerGetActiveScheme(IntPtr.Zero, out IntPtr ptr) != 0) return Guid.Empty;
        try { return Marshal.PtrToStructure<Guid>(ptr); }
        finally { LocalFree(ptr); }
    }

    public static bool SetActive(Guid id)
    {
        var copy = id;
        return PowerSetActiveScheme(IntPtr.Zero, ref copy) == 0;
    }

    /// <summary>Ajoute « Performances optimales » (caché par défaut sur la plupart des PC). Renvoie son identifiant.</summary>
    public static Guid? AddUltimate()
    {
        var source = Ultimate;
        if (PowerDuplicateScheme(IntPtr.Zero, ref source, out IntPtr ptr) != 0) return null;
        try { return Marshal.PtrToStructure<Guid>(ptr); }
        finally { LocalFree(ptr); }
    }

    private static string NameOf(Guid id)
    {
        var copy = id;
        uint size = 0;
        PowerReadFriendlyName(IntPtr.Zero, ref copy, IntPtr.Zero, IntPtr.Zero, null, ref size);
        if (size == 0) return id.ToString();
        var buffer = new byte[size];
        if (PowerReadFriendlyName(IntPtr.Zero, ref copy, IntPtr.Zero, IntPtr.Zero, buffer, ref size) != 0) return id.ToString();
        return System.Text.Encoding.Unicode.GetString(buffer).TrimEnd('\0');
    }

    [DllImport("powrprof.dll")]
    private static extern uint PowerEnumerate(IntPtr root, IntPtr scheme, IntPtr subGroup, uint accessFlags, uint index, byte[] buffer, ref uint size);
    [DllImport("powrprof.dll")]
    private static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
    [DllImport("powrprof.dll")]
    private static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);
    [DllImport("powrprof.dll")]
    private static extern uint PowerDuplicateScheme(IntPtr root, ref Guid source, out IntPtr destination);
    [DllImport("powrprof.dll")]
    private static extern uint PowerReadFriendlyName(IntPtr root, ref Guid scheme, IntPtr subGroup, IntPtr setting, byte[]? buffer, ref uint size);
    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr mem);
}
