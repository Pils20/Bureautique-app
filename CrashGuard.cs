using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace BureautiqueApp;

/// <summary>
/// Filet de sécurité : une erreur imprévue (un bouton qui tombe sur un cas jamais vu) ne ferme plus tout le launcher.
/// L'erreur est notée dans %AppData%\BureautiqueApp\crash.log et une petite notification s'affiche.
/// </summary>
public static class CrashGuard
{
    public static string LogPath => Path.Combine(AppConfig.Folder, "crash.log");
    private static DateTime s_lastToast = DateTime.MinValue;

    public static void Install(Application app)
    {
        // Erreurs sur le fil de l'interface : on les attrape et on continue.
        app.DispatcherUnhandledException += (_, e) =>
        {
            Log("Interface", e.Exception);
            e.Handled = true;
            Notify();
        };
        // Tâches en arrière-plan dont personne n'a lu l'erreur : on la note seulement.
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log("Tâche de fond", e.Exception);
            e.SetObserved();
        };
        // Erreur fatale sur un autre fil : on ne peut pas l'empêcher, mais on la garde pour comprendre.
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log("Fatale", e.ExceptionObject as Exception);
    }

    public static void Log(string where, Exception? ex)
    {
        try
        {
            Directory.CreateDirectory(AppConfig.Folder);
            // Le journal ne grossit pas à l'infini : au-delà de 1 Mo, on repart d'un fichier neuf.
            if (File.Exists(LogPath) && new FileInfo(LogPath).Length > 1_000_000) File.Delete(LogPath);
            File.AppendAllText(LogPath, $"===== {DateTime.Now:yyyy-MM-dd HH:mm:ss} · {where} =====\n{ex}\n\n");
        }
        catch
        {
        }
    }

    private static void Notify()
    {
        // Une seule notification toutes les 10 s, même si l'erreur se répète.
        if (DateTime.Now - s_lastToast < TimeSpan.FromSeconds(10)) return;
        s_lastToast = DateTime.Now;
        try { ToastWindow.Notify("Petit souci évité : l'erreur est notée dans crash.log (Paramètres → dossier des réglages)."); }
        catch { }
    }
}
