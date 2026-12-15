using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using BureautiqueApp.PcTools;

namespace BureautiqueApp;

/// <summary>Page « Optimisation PC » : Démarrage, Nettoyage, Alimentation, Mises à jour.</summary>
public partial class MainWindow
{
    private void InitOptimizePage()
    {
        SetupTabs(OptimizeTabs, OptimizeContent, new[]
        {
            new TabDef("Démarrage", "\uE7E8", BuildStartupTab),
            new TabDef("Nettoyage", "\uE74D", BuildCleanTab),
            new TabDef("Alimentation", "\uE945", BuildPowerTab),
            new TabDef("Mises à jour", "\uE895", BuildUpdatesTab),
        });
    }

    // =====================================================================
    //  Démarrage
    // =====================================================================

    private FrameworkElement BuildStartupTab()
    {
        var list = new StackPanel();
        var status = UiHint("");
        void Load()
        {
            list.Children.Clear();
            var entries = StartupManager.List();
            status.Text = $"{entries.Count(e => e.Enabled)} programme(s) lancé(s) avec Windows sur {entries.Count}.";
            foreach (var entry in entries)
            {
                var e = entry;
                var toggle = UiSwitch(e.Enabled, on =>
                {
                    try { StartupManager.SetEnabled(e, on); status.Text = on ? $"« {e.Name} » se lancera avec Windows." : $"« {e.Name} » ne se lancera plus avec Windows."; }
                    catch (Exception)
                    {
                        ToastWindow.Notify($"« {e.Name} » concerne tous les comptes : lance le launcher en administrateur pour le changer.");
                        Load();
                    }
                });
                string detail = string.Join("  ·  ", new[] { e.Publisher, e.Source }.Where(x => x.Length > 0));
                list.Children.Add(UiRow(e.Name, detail, toggle, e.Command));
                list.Children.Add(UiSeparator());
            }
            if (list.Children.Count > 0) list.Children.RemoveAt(list.Children.Count - 1);
        }
        Load();

        var buttons = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
        buttons.Children.Add(UiButton("Actualiser", "\uE72C", (_, _) => Load()));
        buttons.Children.Add(UiButton("Dossier Démarrage", "\uE838", (_, _) => OpenPath(Environment.GetFolderPath(Environment.SpecialFolder.Startup))));

        var root = new StackPanel();
        root.Children.Add(buttons);
        root.Children.Add(UiCard(list, "Programmes lancés avec Windows",
            "Moins il y en a, plus ton PC démarre vite. Désactiver ne désinstalle rien : tu peux réactiver à tout moment (comme dans le Gestionnaire des tâches)."));
        root.Children.Add(status);
        return root;
    }

    // =====================================================================
    //  Nettoyage
    // =====================================================================

    private FrameworkElement BuildCleanTab()
    {
        var targets = DiskCleaner.Targets();
        var chosen = new HashSet<string>(targets.Where(t => t.DefaultChecked).Select(t => t.Key));
        var sizes = new Dictionary<string, TextBlock>();
        var list = new StackPanel();
        var total = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var result = UiHint("", new Thickness(0, 10, 0, 0));
        Button? clean = null;
        bool confirming = false;
        var confirmTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };

        void UpdateTotal()
        {
            long sum = targets.Where(t => chosen.Contains(t.Key) && t.Size > 0).Sum(t => t.Size);
            bool measuring = targets.Any(t => t.Size < 0);
            total.Text = measuring ? "Analyse en cours…" : $"{DiskCleaner.Format(sum)} à libérer";
            if (clean != null) clean.IsEnabled = !measuring && sum > 0;
        }

        foreach (var t in targets)
        {
            var target = t;
            var size = new TextBlock { Text = "…", FontWeight = FontWeights.SemiBold, MinWidth = 70, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            sizes[t.Key] = size;
            var right = new StackPanel { Orientation = Orientation.Horizontal };
            right.Children.Add(size);
            right.Children.Add(new Border { Width = 14 });
            right.Children.Add(UiSwitch(chosen.Contains(t.Key), on => { if (on) chosen.Add(target.Key); else chosen.Remove(target.Key); UpdateTotal(); }));
            string hint = t.Hint + (t.NeedsAdmin ? "  ·  droits administrateur conseillés" : "");
            list.Children.Add(UiRow(t.Name, hint, right));
            list.Children.Add(UiSeparator());
        }
        list.Children.RemoveAt(list.Children.Count - 1);

        async Task Measure()
        {
            foreach (var t in targets) { t.Size = -1; sizes[t.Key].Text = "…"; }
            UpdateTotal();
            await DiskCleaner.MeasureAsync(targets);
            foreach (var t in targets) sizes[t.Key].Text = DiskCleaner.Format(t.Size);
            UpdateTotal();
        }

        confirmTimer.Tick += (_, _) =>
        {
            confirmTimer.Stop();
            confirming = false;
            if (clean != null) clean.Content = "Nettoyer la sélection";
        };
        clean = UiButton("Nettoyer la sélection", null, async (_, _) =>
        {
            // 1er clic : on demande confirmation (le bouton change de texte 5 s). 2e clic : on supprime.
            long sum = targets.Where(t => chosen.Contains(t.Key) && t.Size > 0).Sum(t => t.Size);
            if (!confirming)
            {
                confirming = true;
                clean!.Content = $"Confirmer : supprimer {DiskCleaner.Format(sum)} ?";
                confirmTimer.Start();
                return;
            }
            confirmTimer.Stop();
            confirming = false;
            clean!.IsEnabled = false;
            clean.Content = "Nettoyage…";
            long freed = await DiskCleaner.CleanAsync(targets.Where(t => chosen.Contains(t.Key)));
            clean.Content = "Nettoyer la sélection";
            result.Text = $"{DiskCleaner.Format(freed)} libérés. Les fichiers utilisés en ce moment ont été laissés.";
            ToastWindow.Notify($"Nettoyage : {DiskCleaner.Format(freed)} libérés");
            await Measure();
        }, accent: true);

        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        actions.Children.Add(UiButton("Analyser", "\uE72C", async (_, _) => await Measure()));
        actions.Children.Add(clean);
        DockPanel.SetDock(actions, Dock.Right);
        head.Children.Add(actions);
        head.Children.Add(total);

        var root = new StackPanel();
        root.Children.Add(head);
        root.Children.Add(UiCard(list, "Fichiers jetables",
            "Seulement des fichiers que Windows et les jeux recréent au besoin. Rien n'est supprimé avant ta confirmation. Les caches de shaders seront recalculés au prochain lancement des jeux (1er chargement un peu plus long)."));
        root.Children.Add(result);
        _ = Measure();
        return root;
    }

    // =====================================================================
    //  Alimentation
    // =====================================================================

    private FrameworkElement BuildPowerTab()
    {
        var plans = new WrapPanel();
        var gameCombo = new ComboBox { Width = 240 };
        var status = UiHint("", new Thickness(0, 8, 0, 0));

        void Load()
        {
            plans.Children.Clear();
            var list = PowerPlans.List();
            foreach (var p in list)
            {
                var plan = p;
                var pill = new RadioButton
                {
                    Style = (Style)FindResource("TabPill"), Content = p.Name, GroupName = "powerplans", IsChecked = p.Active,
                    Margin = new Thickness(0, 0, 8, 8),
                };
                pill.Checked += (_, _) =>
                {
                    if (PowerPlans.SetActive(plan.Id)) status.Text = $"Plan actif : {plan.Name}";
                    else status.Text = "Windows a refusé ce changement.";
                };
                plans.Children.Add(pill);
            }

            gameCombo.Items.Clear();
            foreach (var p in list) gameCombo.Items.Add(new ComboBoxItem { Content = p.Name, Tag = p.Id.ToString() });
            string wanted = _app.Config.PowerGamePlan.Length > 0 ? _app.Config.PowerGamePlan
                : (list.FirstOrDefault(p => p.Id == PowerPlans.HighPerformance) ?? list.FirstOrDefault())?.Id.ToString() ?? "";
            gameCombo.SelectedItem = gameCombo.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == wanted);
        }
        Load();

        gameCombo.SelectionChanged += (_, _) =>
        {
            if (gameCombo.SelectedItem is ComboBoxItem { Tag: string id }) { _app.Config.PowerGamePlan = id; _app.ScheduleSave(); }
        };

        var buttons = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        buttons.Children.Add(UiButton("Ajouter « Performances optimales »", "\uE710", (_, _) =>
        {
            status.Text = PowerPlans.AddUltimate() != null ? "Plan « Performances optimales » ajouté." : "Ce plan n'est pas disponible sur cette version de Windows.";
            Load();
        }));
        buttons.Children.Add(UiButton("Options d'alimentation de Windows", "\uE713", (_, _) => OpenUrl("ms-settings:powersleep")));

        var plansStack = new StackPanel();
        plansStack.Children.Add(plans);
        plansStack.Children.Add(buttons);
        plansStack.Children.Add(status);

        var auto = new StackPanel();
        auto.Children.Add(UiRow("Changer de plan pendant les jeux", "Quand un jeu passe en plein écran, puis retour au plan d'avant en sortant",
            UiSwitch(_app.Config.PowerGameAuto, on => { _app.Config.PowerGameAuto = on; _app.ScheduleSave(); })));
        auto.Children.Add(UiRow("Plan à utiliser en jeu", null, gameCombo));

        var root = new StackPanel();
        root.Children.Add(UiCard(plansStack, "Plan d'alimentation",
            "« Performances élevées » garde le processeur à fond (plus réactif, consomme plus). « Équilibré » baisse sa vitesse quand il ne fait rien."));
        root.Children.Add(UiCard(auto, "Automatique en jeu"));
        return root;
    }

    // =====================================================================
    //  Mises à jour
    // =====================================================================

    private FrameworkElement BuildUpdatesTab()
    {
        var list = new StackPanel();
        var status = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Text = "Clique sur « Rechercher »." };
        Button? all = null;

        async Task Search()
        {
            status.Text = "Recherche des mises à jour…";
            list.Children.Clear();
            if (all != null) all.IsEnabled = false;
            var (updates, error) = await AppUpdates.ListAsync();
            if (error != null) { status.Text = error; return; }
            status.Text = updates.Count == 0 ? "Tout est à jour." : $"{updates.Count} mise(s) à jour disponible(s)";
            if (all != null) all.IsEnabled = updates.Count > 0;
            foreach (var u in updates)
            {
                var update = u;
                Button? one = null;
                one = UiButton("Mettre à jour", null, async (_, _) =>
                {
                    one!.IsEnabled = false;
                    one.Content = "En cours…";
                    bool ok = await AppUpdates.UpgradeAsync(update.Id);
                    one.Content = ok ? "À jour ✓" : "Échec";
                });
                list.Children.Add(UiRow(u.Name, $"{u.Current}  →  {u.Available}", one, u.Id));
                list.Children.Add(UiSeparator());
            }
            if (list.Children.Count > 0) list.Children.RemoveAt(list.Children.Count - 1);
        }

        all = UiButton("Tout mettre à jour", "\uE896", async (_, _) =>
        {
            all!.IsEnabled = false;
            status.Text = "Mise à jour de tout… (certains logiciels peuvent demander une autorisation Windows)";
            await AppUpdates.UpgradeAsync(null);
            await Search();
        }, accent: true);
        all.IsEnabled = false;

        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        actions.Children.Add(UiButton("Rechercher", "\uE721", async (_, _) => await Search()));
        actions.Children.Add(all);
        DockPanel.SetDock(actions, Dock.Right);
        head.Children.Add(actions);
        head.Children.Add(status);

        // Pilote de la carte graphique : géré par le logiciel du fabricant.
        var gpu = GpuVendor.Current;
        var driver = new StackPanel();
        var (name, app, url) = gpu switch
        {
            GpuVendor.Kind.Nvidia => ("NVIDIA", @"C:\Program Files\NVIDIA Corporation\NVIDIA app\CEF\NVIDIA app.exe", "https://www.nvidia.com/fr-fr/drivers/"),
            GpuVendor.Kind.Intel => ("Intel", "", "https://www.intel.fr/content/www/fr/fr/support/detect.html"),
            _ => ("AMD", @"C:\Program Files\AMD\CNext\CNext\RadeonSoftware.exe", "https://www.amd.com/fr/support/download/drivers.html"),
        };
        var driverButtons = new WrapPanel();
        if (app.Length > 0 && File.Exists(app))
            driverButtons.Children.Add(UiButton($"Ouvrir le logiciel {name}", "\uE7F4", (_, _) => OpenPath(app), accent: true));
        driverButtons.Children.Add(UiButton($"Pilotes {name} (site officiel)", "\uE774", (_, _) => OpenUrl(url)));
        driver.Children.Add(driverButtons);

        var root = new StackPanel();
        root.Children.Add(head);
        root.Children.Add(UiCard(list, "Logiciels", "Via winget, le gestionnaire de logiciels de Windows. Les jeux Steam/Epic se mettent à jour dans leur launcher."));
        root.Children.Add(UiCard(driver, $"Pilote de la carte graphique ({name})",
            "Le plus sûr pour les pilotes : le logiciel du fabricant (il garde tes réglages)."));
        _ = Search();
        return root;
    }
}
