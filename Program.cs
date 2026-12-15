using System;
using System.Linq;
using System.Threading;
using System.Windows;

namespace BureautiqueApp;

internal static class Program
{
    private static AppController? _controller;

    [STAThread]
    private static void Main(string[] args)
    {
        // Une seule copie de l'appli à la fois.
        using var mutex = new Mutex(true, "BureautiqueApp_Leo_SingleInstance", out bool isFirst);
        if (!isFirst && args.Contains("--restart", StringComparer.OrdinalIgnoreCase))
        {
            // Relance (ex : en administrateur) : on attend que l'ancienne copie se ferme.
            try { isFirst = mutex.WaitOne(TimeSpan.FromSeconds(10)); }
            catch (AbandonedMutexException) { isFirst = true; }
        }
        if (!isFirst)
        {
            MessageBox.Show("BlopbLauncher tourne déjà.\nCherche son icône à côté de l'horloge (flèche ^).",
                            "BlopbLauncher", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        // Réglages pour les widgets (WinForms) : netteté sur tous les écrans + style moderne.
        System.Windows.Forms.Application.SetHighDpiMode(System.Windows.Forms.HighDpiMode.PerMonitorV2);
        System.Windows.Forms.Application.EnableVisualStyles();
        System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);

        // Fluidité : WPF limite les animations à 60 images/s par défaut ; on monte au maximum de l'écran (240 Hz).
        System.Windows.Media.Animation.Timeline.DesiredFrameRateProperty.OverrideMetadata(
            typeof(System.Windows.Media.Animation.Timeline),
            new FrameworkPropertyMetadata { DefaultValue = UiFrameRate.Max });

        // Moins de longues pauses du ramasse-miettes pendant les animations (évite les micro-saccades).
        System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.SustainedLowLatency;

        // L'interface (WPF). Elle ne s'arrête que quand on clique sur « Quitter ».
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        CrashGuard.Install(app);
        var theme = (ResourceDictionary)Application.LoadComponent(
            new Uri("/BureautiqueApp;component/Theme.xaml", UriKind.Relative));
        app.Resources.MergedDictionaries.Add(theme);

        bool startHidden = args.Contains("--tray", StringComparer.OrdinalIgnoreCase);
        app.Startup += (_, _) => _controller = new AppController(startHidden);
        app.Run();
    }
}
