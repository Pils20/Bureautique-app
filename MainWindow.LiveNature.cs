using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace BureautiqueApp;

/// <summary>
/// Page « Live Nature » : webcams des pistes (Ancelle, Serre Chevalier, Avoriaz, Isola 2000, Valberg).
/// Le lecteur vidéo (WebView2) n'existe que quand la page est affichée : en la quittant, il est
/// complètement libéré (zéro processeur, zéro réseau, zéro lag en jeu).
/// </summary>
public partial class MainWindow
{
    private WebView2? _liveWeb;
    private LiveCam? _liveCam;
    private bool _liveUpdating;
    private bool _liveExpanded;

    private SkiResort CurrentResort =>
        (LiveResorts.SelectedItem as ResortItem)?.Resort ?? LiveNatureCatalog.Resorts[0];

    private sealed record ResortItem(SkiResort Resort)
    {
        public override string ToString() => Resort.Name;
    }

    private sealed record CamItem(LiveCam Cam)
    {
        public override string ToString() => Cam.Altitude > 0 ? $"{Cam.Name} · {Cam.Altitude} m" : Cam.Name;
    }

    private void InitLiveNaturePage()
    {
        _liveUpdating = true;
        var items = LiveNatureCatalog.Resorts.Select(r => new ResortItem(r)).ToList();
        LiveResorts.ItemsSource = items;
        LiveResorts.SelectedItem = items.FirstOrDefault(i => i.Resort.Name == _app.Config.LiveResort) ?? items[0];
        _liveUpdating = false;
        FillLiveCams();
    }

    private void FillLiveCams()
    {
        _liveUpdating = true;
        var cams = CurrentResort.Cams.Select(c => new CamItem(c)).ToList();
        LiveCams.ItemsSource = cams;
        LiveCams.SelectedItem = cams.FirstOrDefault(c => c.Cam.Name == _app.Config.LiveCam) ?? cams.FirstOrDefault();
        _liveUpdating = false;
        _liveCam = (LiveCams.SelectedItem as CamItem)?.Cam;
    }

    private void LiveResorts_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_liveUpdating || LiveResorts.SelectedItem is not ResortItem r) return;
        _app.Config.LiveResort = r.Resort.Name;
        _app.Config.LiveCam = "";
        _app.Config.Save();
        FillLiveCams();
        NavigateLive();
    }

    private void LiveCams_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_liveUpdating || LiveCams.SelectedItem is not CamItem c) return;
        _liveCam = c.Cam;
        _app.Config.LiveCam = c.Cam.Name;
        _app.Config.Save();
        NavigateLive();
    }

    /// <summary>Page affichée → on crée le lecteur ; page quittée → on le détruit.</summary>
    private void UpdateLiveNaturePage(bool visible)
    {
        if (visible) _ = StartLiveAsync();
        else CloseLiveNature();
    }

    private async Task StartLiveAsync()
    {
        if (_liveWeb != null) return;
        LivePlaceholder.Visibility = Visibility.Visible;
        LivePlaceholderText.Text = "Chargement de la caméra…";
        var web = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, 14, 14, 22) };
        _liveWeb = web;
        LiveHost.Children.Add(web);
        try
        {
            string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BureautiqueApp", "WebView2");
            var env = await CoreWebView2Environment.CreateAsync(null, data);
            await web.EnsureCoreWebView2Async(env);
            if (_liveWeb != web) return; // page quittée pendant le chargement
            var core = web.CoreWebView2;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
            // Liens qui ouvriraient une nouvelle fenêtre → ton navigateur habituel.
            core.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                OpenUrl(e.Uri);
            };
            core.NavigationCompleted += (_, e) =>
            {
                LivePlaceholder.Visibility = e.IsSuccess ? Visibility.Collapsed : Visibility.Visible;
                if (!e.IsSuccess)
                    LivePlaceholderText.Text = "Caméra injoignable pour l'instant (hors saison, maintenance ou connexion). « Page officielle » montre les autres.";
            };
            NavigateLive();
        }
        catch (WebView2RuntimeNotFoundException)
        {
            LivePlaceholderText.Text = "WebView2 manque : installe-le depuis l'onglet IA locale (Dépendances), ou utilise « Navigateur ».";
        }
        catch (Exception ex)
        {
            LivePlaceholderText.Text = "Lecteur indisponible : " + ex.Message;
        }
    }

    private void NavigateLive()
    {
        if (_liveWeb?.CoreWebView2 == null || _liveCam == null) return;
        LivePlaceholder.Visibility = Visibility.Visible;
        LivePlaceholderText.Text = $"Chargement : {CurrentResort.Name} · {_liveCam.Name}…";
        try { _liveWeb.CoreWebView2.Navigate(_liveCam.Url); }
        catch { }
    }

    /// <summary>Libère complètement le lecteur (appelé en quittant la page ou en fermant la fenêtre).</summary>
    private void CloseLiveNature()
    {
        if (_liveWeb == null) return;
        var web = _liveWeb;
        _liveWeb = null;
        LiveHost.Children.Remove(web);
        try { web.Dispose(); } catch { }
    }

    private void LiveReload_Click(object sender, RoutedEventArgs e)
    {
        if (_liveWeb?.CoreWebView2 != null) NavigateLive();
        else _ = StartLiveAsync();
    }

    private void LiveOpenBrowser_Click(object sender, RoutedEventArgs e)
    {
        if (_liveCam != null) OpenUrl(_liveCam.Url);
    }

    private void LiveOfficial_Click(object sender, RoutedEventArgs e) => OpenUrl(CurrentResort.OfficialPage);

    private void LiveExpand_Click(object sender, RoutedEventArgs e)
    {
        _liveExpanded = !_liveExpanded;
        LiveHeader.Visibility = _liveExpanded ? Visibility.Collapsed : Visibility.Visible;
        LiveExpandIcon.Text = _liveExpanded ? "" : "";
    }
}
