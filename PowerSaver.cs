using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace BureautiqueApp;

/// <summary>
/// Fait consommer le moins possible à l'appli quand sa fenêtre est fermée :
/// - « mode efficacité » de Windows 11 (EcoQoS, la petite feuille verte du Gestionnaire des tâches) :
///   Windows fait tourner l'appli au plus bas, sans réveiller le processeur pour rien ;
/// - priorité basse : un jeu passe toujours avant ;
/// - mémoire rendue à Windows après la fermeture de la fenêtre.
/// </summary>
public static class PowerSaver
{
    private const int ProcessPowerThrottling = 4;
    private const uint ExecutionSpeed = 0x1, IgnoreTimerResolution = 0x4;

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_POWER_THROTTLING_STATE
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessInformation(IntPtr process, int infoClass, ref PROCESS_POWER_THROTTLING_STATE info, int size);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("psapi.dll")]
    private static extern bool EmptyWorkingSet(IntPtr process);

    public static bool InBackground { get; private set; }

    /// <param name="background">Vrai quand la fenêtre est fermée (l'appli tourne juste près de l'horloge).</param>
    public static void SetBackground(bool background)
    {
        InBackground = background;
        try
        {
            var state = new PROCESS_POWER_THROTTLING_STATE
            {
                Version = 1,
                ControlMask = ExecutionSpeed | IgnoreTimerResolution,
                StateMask = background ? ExecutionSpeed | IgnoreTimerResolution : 0
            };
            SetProcessInformation(GetCurrentProcess(), ProcessPowerThrottling, ref state, Marshal.SizeOf<PROCESS_POWER_THROTTLING_STATE>());

            using var process = Process.GetCurrentProcess();
            process.PriorityClass = background ? ProcessPriorityClass.BelowNormal : ProcessPriorityClass.Normal;
        }
        catch
        {
            // Windows 10 ancien : pas de mode efficacité, ce n'est pas grave.
        }
    }

    /// <summary>Libère la mémoire inutilisée (après la fermeture de la fenêtre principale).</summary>
    public static void TrimMemory()
    {
        try
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            GC.Collect();
            EmptyWorkingSet(GetCurrentProcess());
        }
        catch
        {
            // sans importance
        }
    }
}
