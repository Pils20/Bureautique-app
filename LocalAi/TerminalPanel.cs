using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace BureautiqueApp.LocalAi;

/// <summary>
/// Le terminal intégré : un WebView2 (le moteur d'Edge, déjà dans Windows 11) qui affiche xterm.js,
/// le même composant de terminal que VS Code. Les fichiers sont dans Assets\Terminal (aucun accès internet).
/// Créé seulement quand on ouvre l'onglet IA locale, et libéré avec la fenêtre (les sessions, elles, continuent).
/// </summary>
public sealed class TerminalPanel : Grid
{
    private const string HostName = "blopb-terminal.example";

    private readonly WebView2 _web = new();
    private bool _ready;
    private bool _disposed;
    private readonly List<string> _pending = new();             // messages en attente du chargement de la page
    private readonly Dictionary<int, StringBuilder> _outBuffers = new();
    private readonly object _outLock = new();
    private bool _flushQueued;
    private readonly Dictionary<int, TerminalSession> _attached = new();

    /// <summary>Taille actuelle du terminal (pour démarrer les nouvelles sessions directement à la bonne taille).</summary>
    public static int Cols { get; private set; } = 120;
    public static int Rows { get; private set; } = 30;

    public int? ActiveId { get; private set; }

    /// <summary>Erreur d'initialisation (WebView2 absent…), sinon null.</summary>
    public event Action<string>? Failed;
    public event Action<double>? FontSizeChanged;

    public TerminalPanel(double fontSize)
    {
        _web.DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, 14, 14, 22);
        Children.Add(_web);
        _ = InitAsync(fontSize);
    }

    private async Task InitAsync(double fontSize)
    {
        try
        {
            string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                       "BureautiqueApp", "WebView2");
            var env = await CoreWebView2Environment.CreateAsync(null, data);
            await _web.EnsureCoreWebView2Async(env);
            if (_disposed) return;

            var core = _web.CoreWebView2;
            var s = core.Settings;
            s.AreDefaultContextMenusEnabled = false;  // clic droit = copier / coller (géré par le terminal)
            s.AreDevToolsEnabled = false;
            s.AreBrowserAcceleratorKeysEnabled = false; // F5, Ctrl+F, Ctrl+P… vont au terminal, pas au navigateur
            s.IsStatusBarEnabled = false;
            s.IsZoomControlEnabled = false;             // Ctrl+molette = taille du texte du terminal
            s.IsGeneralAutofillEnabled = false;
            s.IsPasswordAutosaveEnabled = false;

            string folder = Path.Combine(AppContext.BaseDirectory, "Assets", "Terminal");
            if (!File.Exists(Path.Combine(folder, "terminal.html")))
            {
                Failed?.Invoke("Fichiers du terminal introuvables (Assets\\Terminal). Recompile le projet.");
                return;
            }
            core.SetVirtualHostNameToFolderMapping(HostName, folder, CoreWebView2HostResourceAccessKind.Deny);
            core.WebMessageReceived += OnMessage;
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.NavigationStarting += (_, e) =>
            {
                if (!e.Uri.StartsWith($"https://{HostName}/", StringComparison.OrdinalIgnoreCase)) e.Cancel = true;
            };
            core.ProcessFailed += (_, _) => Dispatcher.BeginInvoke(new Action(Reload));
            _pending.Insert(0, Json(new { t = "init", build = Environment.OSVersion.Version.Build, font = fontSize }));
            core.Navigate($"https://{HostName}/terminal.html");
        }
        catch (WebView2RuntimeNotFoundException)
        {
            Failed?.Invoke("Le moteur WebView2 de Microsoft est absent. Installe « WebView2 Runtime » (gratuit, sur le site de Microsoft), " +
                           "ou utilise le bouton « Fenêtre séparée ».");
        }
        catch (Exception ex)
        {
            Failed?.Invoke("Terminal intégré indisponible : " + ex.Message);
        }
    }

    /// <summary>La page a planté (rare) : on la recharge et on rebranche les sessions.</summary>
    private void Reload()
    {
        if (_disposed || _web.CoreWebView2 == null) return;
        _ready = false;
        var sessions = new List<TerminalSession>(_attached.Values);
        foreach (var s in sessions) s.Detach();
        _attached.Clear();
        _pending.Clear();
        _pending.Add(Json(new { t = "init", build = Environment.OSVersion.Version.Build }));
        int? active = ActiveId;
        foreach (var s in sessions) Attach(s);
        if (active != null) Show(active.Value);
        _web.CoreWebView2.Reload();
    }

    private static string Json(object o) => JsonSerializer.Serialize(o);

    private void Post(string json)
    {
        if (_disposed) return;
        if (!_ready || _web.CoreWebView2 == null) { _pending.Add(json); return; }
        try { _web.CoreWebView2.PostWebMessageAsJson(json); } catch { }
    }

    // =====================================================================
    //  Sessions
    // =====================================================================

    /// <summary>Branche une session : l'écran déjà affiché est restauré, puis la suite arrive en direct.</summary>
    public void Attach(TerminalSession session)
    {
        if (_attached.ContainsKey(session.Id)) return;
        _attached[session.Id] = session;
        Post(Json(new { t = "open", id = session.Id }));
        string replay = session.Attach(OnSessionOutput);
        for (int i = 0; i < replay.Length; i += 64 * 1024)
            Post(Json(new { t = "out", id = session.Id, d = replay.Substring(i, Math.Min(64 * 1024, replay.Length - i)) }));
        if (session.HasExited) Post(Json(new { t = "exit", id = session.Id, code = session.ExitCode ?? 0 }));
        else session.Exited += OnSessionExited;
    }

    public void Show(int id)
    {
        ActiveId = id;
        Post(Json(new { t = "show", id }));
    }

    /// <summary>Ferme l'onglet côté affichage (la session doit être arrêtée par l'appelant).</summary>
    public void Remove(int id)
    {
        if (_attached.Remove(id, out var s))
        {
            s.Detach();
            s.Exited -= OnSessionExited;
        }
        lock (_outLock) _outBuffers.Remove(id);
        Post(Json(new { t = "close", id }));
        if (ActiveId == id) ActiveId = null;
    }

    public void Clear(int id) => Post(Json(new { t = "clear", id }));

    public void SetFontSize(double size) => Post(Json(new { t = "font", d = size }));

    public void FocusTerminal()
    {
        _web.Focus();
        Post(Json(new { t = "focus" }));
    }

    // Sortie du programme (thread de fond) → regroupée puis envoyée à la page à la prochaine image.
    private void OnSessionOutput(TerminalSession s, string text)
    {
        lock (_outLock)
        {
            if (!_outBuffers.TryGetValue(s.Id, out var sb)) _outBuffers[s.Id] = sb = new StringBuilder();
            sb.Append(text);
            if (_flushQueued) return;
            _flushQueued = true;
        }
        Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(FlushOutput));
    }

    private void FlushOutput()
    {
        List<(int id, string text)> chunks = new();
        lock (_outLock)
        {
            _flushQueued = false;
            foreach (var kv in _outBuffers)
                if (kv.Value.Length > 0)
                {
                    chunks.Add((kv.Key, kv.Value.ToString()));
                    kv.Value.Clear();
                }
        }
        foreach (var (id, text) in chunks)
            for (int i = 0; i < text.Length; i += 64 * 1024)
                Post(Json(new { t = "out", id, d = text.Substring(i, Math.Min(64 * 1024, text.Length - i)) }));
    }

    private void OnSessionExited(TerminalSession s)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            FlushOutput();
            Post(Json(new { t = "exit", id = s.Id, code = s.ExitCode ?? 0 }));
        }));
    }

    // =====================================================================
    //  Messages de la page
    // =====================================================================

    private void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var m = doc.RootElement;
            string t = m.GetProperty("t").GetString() ?? "";
            int id = m.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.Number ? idEl.GetInt32() : 0;
            _attached.TryGetValue(id, out var session);

            switch (t)
            {
                case "ready":
                    _ready = true;
                    var pending = _pending.ToArray();
                    _pending.Clear();
                    foreach (var p in pending) Post(p);
                    break;
                case "in":
                    string d = m.GetProperty("d").GetString() ?? "";
                    if (m.TryGetProperty("b", out _)) session?.WriteBinary(d);
                    else session?.Write(d);
                    break;
                case "resize":
                    int c = m.GetProperty("c").GetInt32(), r = m.GetProperty("r").GetInt32();
                    if (c > 4 && r > 2)
                    {
                        Cols = c;
                        Rows = r;
                        session?.Resize(c, r);
                    }
                    break;
                case "copy":
                    SetClipboard(m.GetProperty("d").GetString() ?? "");
                    break;
                case "paste":
                    string text = GetClipboard();
                    if (text.Length > 0) Post(Json(new { t = "paste", id, d = text }));
                    break;
                case "font":
                    FontSizeChanged?.Invoke(m.GetProperty("d").GetDouble());
                    break;
            }
        }
        catch
        {
            // Message inattendu : ignoré.
        }
    }

    // Le presse-papiers peut être bloqué un instant par une autre appli : on réessaie un peu.
    private static void SetClipboard(string text)
    {
        if (text.Length == 0) return;
        for (int i = 0; i < 5; i++)
        {
            try { Clipboard.SetText(text); return; }
            catch { System.Threading.Thread.Sleep(30); }
        }
    }

    private static string GetClipboard()
    {
        for (int i = 0; i < 5; i++)
        {
            try { return Clipboard.ContainsText() ? Clipboard.GetText() : ""; }
            catch { System.Threading.Thread.Sleep(30); }
        }
        return "";
    }

    /// <summary>Libère l'affichage (fermeture de la fenêtre). Les sessions continuent de tourner.</summary>
    public void DisposeView()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var s in _attached.Values)
        {
            s.Detach();
            s.Exited -= OnSessionExited;
        }
        _attached.Clear();
        try { _web.Dispose(); } catch { }
    }
}
