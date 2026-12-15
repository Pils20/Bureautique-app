using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using BureautiqueApp.PcTools;

namespace BureautiqueApp;

/// <summary>
/// Page « Accès à distance » (Système &amp; réseau) : contrôler ce PC depuis le téléphone, même hors de chez soi.
/// RustDesk (conseillé : fluide, réglable, sans compte) et Chrome Remote Desktop en secours.
/// </summary>
public partial class MainWindow
{
    private TextBlock? _rdId, _rdState;
    private Button? _rdServiceButton;
    private string? _rdServiceStateValue;

    private void InitRemotePage()
    {
        SetupTabs(RemoteTabs, RemoteContent, new[]
        {
            new TabDef("RustDesk (conseillé)", "", BuildRustDeskTab),
            new TabDef("Sur l'iPhone", "", BuildPhoneTab),
            new TabDef("Chrome Remote Desktop", "", BuildChromeRemoteTab),
        });
    }

    // =====================================================================
    //  RustDesk
    // =====================================================================

    private FrameworkElement BuildRustDeskTab()
    {
        var stack = new StackPanel();

        // Identifiant en grand + copier.
        _rdId = new TextBlock { Text = "…", FontSize = 34, FontWeight = FontWeights.Bold, FontFamily = (FontFamily)FindResource("TitleFont") };
        _rdId.SetResourceReference(TextBlock.ForegroundProperty, "AccentLightBrush");
        var copy = UiButton("Copier", "", (_, _) =>
        {
            if (_rdId?.Text is { Length: >= 6 } id && char.IsDigit(id[0])) { try { Clipboard.SetText(id.Replace(" ", "")); ToastWindow.Notify("Identifiant copié"); } catch { } }
        });
        var idRow = new DockPanel();
        DockPanel.SetDock(copy, Dock.Right);
        copy.VerticalAlignment = VerticalAlignment.Center;
        idRow.Children.Add(copy);
        idRow.Children.Add(_rdId);

        _rdState = new TextBlock { FontSize = 13, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
        var idCard = new StackPanel();
        idCard.Children.Add(idRow);
        idCard.Children.Add(_rdState);
        stack.Children.Add(UiCard(idCard, "Identifiant de ce PC", "À taper dans l'appli RustDesk de ton téléphone, avec ton mot de passe."));

        // Installation, ouverture, service.
        var actions = new WrapPanel();
        actions.Children.Add(UiButton("Installer / mettre à jour", "", (_, _) =>
        {
            RemoteAccess.InstallOrUpdate();
            if (_rdState != null) _rdState.Text = "Installation en cours dans la console… Clique sur « Actualiser » quand elle affiche « Terminé ».";
        }, accent: RemoteAccess.FindExe() == null));
        actions.Children.Add(UiButton("Ouvrir RustDesk", "", (_, _) =>
        {
            string? exe = RemoteAccess.FindExe();
            if (exe != null) RemoteAccess.Open(exe);
            else if (_rdState != null) _rdState.Text = "RustDesk n'est pas installé : clique sur « Installer ».";
        }));
        _rdServiceButton = UiButton("Service", "", (_, _) =>
        {
            bool running = _rdServiceStateValue == "RUNNING";
            if (!RemoteAccess.SetService(!running)) { if (_rdState != null) _rdState.Text = "Autorisation administrateur refusée : rien n'a changé."; return; }
            var later = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            later.Tick += (_, _) => { later.Stop(); RefreshRustDesk(); };
            later.Start();
        });
        actions.Children.Add(_rdServiceButton);
        actions.Children.Add(UiButton("Actualiser", "", (_, _) => RefreshRustDesk()));
        stack.Children.Add(UiCard(actions, "RustDesk", "Logiciel officiel, open source et chiffré. Le service le garde prêt même quand tu n'es pas devant le PC (il démarre avec Windows)."));

        // Mot de passe : réglé dans RustDesk, jamais par le launcher.
        stack.Children.Add(UiCard(new StackPanel
        {
            Children =
            {
                UiHint("1. Clique sur « Ouvrir RustDesk ».\n" +
                       "2. Réglages (⋮ à côté de ton identifiant) → Sécurité → « Déverrouiller les paramètres de sécurité ».\n" +
                       "3. Dans « Mot de passe », choisis « Utiliser un mot de passe permanent » et définis-en un long (12 caractères ou plus, pas celui d'un autre compte).\n" +
                       "Sans mot de passe permanent, RustDesk en génère un temporaire qui change : tu ne pourrais pas te connecter de loin."),
            },
        }, "Mot de passe permanent (obligatoire pour te connecter de loin)",
           "Le launcher ne lit ni ne garde jamais ce mot de passe : il reste dans RustDesk."));

        stack.Children.Add(UiCard(UiHint(
            "• Ne donne jamais ton identifiant + mot de passe à quelqu'un d'autre : c'est la clé de ton PC.\n" +
            "• Un « support technique » qui te demande d'installer RustDesk ou de lui donner ces infos, c'est une arnaque.\n" +
            "• Le PC doit être allumé (ou en veille avec réveil réseau) pour que tu t'y connectes.\n" +
            "• Si c'est lent, c'est souvent le relais gratuit de RustDesk : réessaie, ou passe par Chrome Remote Desktop."),
            "Sécurité et bon à savoir"));

        RefreshRustDesk();
        return stack;
    }

    private async void RefreshRustDesk()
    {
        if (_rdId == null || _rdState == null || _rdServiceButton == null) return;
        if (RemoteAccess.FindExe() == null)
        {
            _rdId.Text = "Pas installé";
            _rdState.Text = "Clique sur « Installer / mettre à jour » (une console s'ouvre, 1 à 2 minutes).";
            _rdServiceButton.IsEnabled = false;
            return;
        }
        _rdState.Text = "Lecture…";
        var idTask = RemoteAccess.ReadIdAsync();
        var stateTask = RemoteAccess.ServiceStateAsync();
        string? id = await idTask;
        _rdServiceStateValue = await stateTask;

        _rdId.Text = id == null ? "Ouvre RustDesk une fois" : FormatId(id);
        bool running = _rdServiceStateValue == "RUNNING";
        _rdState.Text = _rdServiceStateValue switch
        {
            "RUNNING" => "✅ Prêt : tu peux te connecter depuis ton téléphone (n'oublie pas le mot de passe permanent).",
            null => "⚠ Service introuvable : ouvre RustDesk et accepte l'installation du service (bandeau en bas de sa fenêtre).",
            _ => "⏸ Service arrêté : on ne peut pas se connecter à ce PC tant qu'il n'est pas démarré.",
        };
        _rdServiceButton.IsEnabled = _rdServiceStateValue != null;
        if (_rdServiceButton.Content is StackPanel sp && sp.Children.Count > 1 && sp.Children[1] is TextBlock label)
            label.Text = running ? "Arrêter le service" : "Démarrer le service";
    }

    /// <summary>« 123456789 » → « 123 456 789 » (plus facile à recopier sur le téléphone).</summary>
    private static string FormatId(string id)
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < id.Length; i++)
        {
            if (i > 0 && (id.Length - i) % 3 == 0) sb.Append(' ');
            sb.Append(id[i]);
        }
        return sb.ToString();
    }

    // =====================================================================
    //  iPhone
    // =====================================================================

    private FrameworkElement BuildPhoneTab()
    {
        var stack = new StackPanel();
        stack.Children.Add(UiCard(new StackPanel
        {
            Children =
            {
                UiHint("1. Sur l'iPhone, installe « RustDesk Remote Desktop » depuis l'App Store (gratuit).\n" +
                       "2. Ouvre-la, tape l'identifiant affiché dans l'onglet RustDesk, puis « Se connecter ».\n" +
                       "3. Entre ton mot de passe permanent. Coche « Se souvenir » si l'iPhone est verrouillé par code ou Face ID.\n" +
                       "4. Ça marche en Wi-Fi comme en 4G/5G, de n'importe où."),
            },
        }, "Se connecter depuis l'iPhone"));
        var store = UiButton("Ouvrir la page App Store", "", (_, _) => RemoteAccess.Open(RemoteAccess.IosAppUrl));
        store.HorizontalAlignment = HorizontalAlignment.Left;
        stack.Children.Add(UiCard(store, "Lien de l'appli", "Ouvre la page officielle dans ton navigateur (pratique pour l'envoyer sur ton téléphone)."));
        stack.Children.Add(UiCard(UiHint(
            "• Mode souris ou pavé tactile : bouton en bas de l'écran pendant la connexion.\n" +
            "• Clavier : icône clavier (Ctrl, Alt, Win et raccourcis inclus).\n" +
            "• Tes deux écrans : choisis lequel afficher en haut de la session.\n" +
            "• Qualité : réglages de la session → privilégie « Fluidité » en 4G, « Qualité » en Wi-Fi."),
            "Astuces pendant la session"));
        return stack;
    }

    // =====================================================================
    //  Chrome Remote Desktop (secours)
    // =====================================================================

    private FrameworkElement BuildChromeRemoteTab()
    {
        var stack = new StackPanel();
        var open = UiButton("Configurer Chrome Remote Desktop", "", (_, _) => RemoteAccess.Open(RemoteAccess.ChromeRemoteUrl), accent: true);
        open.HorizontalAlignment = HorizontalAlignment.Left;
        stack.Children.Add(UiCard(open, "Solution de secours",
            "Le plus simple : il passe par ton compte Google et ses serveurs. Moins fluide que RustDesk, mais très stable si le relais de RustDesk est lent."));
        stack.Children.Add(UiCard(UiHint(
            "1. Sur le PC : la page s'ouvre dans ton navigateur → « Configurer l'accès à distance » → installe l'hôte → choisis un nom et un code PIN (6 chiffres ou plus).\n" +
            "2. Sur l'iPhone : installe « Chrome Remote Desktop » depuis l'App Store et connecte-toi avec le même compte Google.\n" +
            "3. Ton PC apparaît dans la liste : touche-le et entre le code PIN."),
            "Mise en place"));
        return stack;
    }
}
