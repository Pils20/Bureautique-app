using System;
using System.Collections.Generic;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace BureautiqueApp;

public enum HotkeyAction
{
    OpenApp,
    ToggleCrosshair,
    ToggleWidgets,
    Resolution,      // Argument = "1920x1080"
    Frequency,       // Argument = "144"
    ColorPreset,     // Argument = clé du préréglage ("valorant"…)
    ConfirmDisplay,  // valide tout de suite un changement d'affichage en attente
    ToggleFpsOverlay,
    Screenshot,      // capture de l'écran principal (Outils → Captures)
    SaveReplay,      // « enregistrer les 30 dernières secondes » (Xbox Game Bar)
    BigPicture       // ouvre le mode Big Picture (plein écran, manette)
}

/// <summary>Un raccourci : une combinaison de touches → une action.</summary>
public class HotkeyBinding
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public HotkeyAction Action { get; set; }
    public string Argument { get; set; } = "";
    public string? Device { get; set; }   // écran visé (null = écran principal)
    public uint Modifiers { get; set; }   // 1 = Alt, 2 = Ctrl, 4 = Maj, 8 = Windows
    public uint Key { get; set; }         // code de touche Windows (VK)
}

/// <summary>Textes lisibles pour les raccourcis.</summary>
public static class HotkeyText
{
    public static string Combo(uint modifiers, uint vk)
    {
        var parts = new List<string>();
        if ((modifiers & 2) != 0) parts.Add("Ctrl");
        if ((modifiers & 1) != 0) parts.Add("Alt");
        if ((modifiers & 4) != 0) parts.Add("Maj");
        if ((modifiers & 8) != 0) parts.Add("Win");
        parts.Add(KeyName(vk));
        return string.Join(" + ", parts);
    }

    public static string Combo(HotkeyBinding b) => Combo(b.Modifiers, b.Key);

    public static string KeyName(uint vk)
    {
        var key = KeyInterop.KeyFromVirtualKey((int)vk);
        return key switch
        {
            >= Key.D0 and <= Key.D9 => ((int)(key - Key.D0)).ToString(),
            >= Key.NumPad0 and <= Key.NumPad9 => "Pavé " + (int)(key - Key.NumPad0),
            Key.Return => "Entrée",
            Key.Space => "Espace",
            Key.Escape => "Échap",
            Key.Back => "Retour",
            Key.Add => "Pavé +",
            Key.Subtract => "Pavé -",
            Key.Multiply => "Pavé *",
            Key.Divide => "Pavé /",
            Key.Up => "↑",
            Key.Down => "↓",
            Key.Left => "←",
            Key.Right => "→",
            Key.PageUp => "Page ↑",
            Key.PageDown => "Page ↓",
            _ => key.ToString()
        };
    }

    public static string Describe(HotkeyBinding b)
    {
        string screen = b.Device == null ? "" : $"  ·  {b.Device.Replace(@"\\.\", "")}";
        return b.Action switch
        {
            HotkeyAction.OpenApp => "Ouvrir l'appli",
            HotkeyAction.ToggleCrosshair => "Crosshair on / off",
            HotkeyAction.ToggleWidgets => "Afficher / masquer les widgets",
            HotkeyAction.Resolution => $"Résolution {b.Argument.Replace("x", " × ")}{screen}",
            HotkeyAction.Frequency => $"Fréquence {b.Argument} Hz{screen}",
            HotkeyAction.ColorPreset => $"Couleurs : {ColorPresets.Label(b.Argument)}{screen}",
            HotkeyAction.ConfirmDisplay => "Valider le changement d'affichage",
            HotkeyAction.ToggleFpsOverlay => "Overlay FPS on / off",
            HotkeyAction.Screenshot => "Capture d'écran",
            HotkeyAction.SaveReplay => "Clip des 30 dernières secondes",
            HotkeyAction.BigPicture => "Mode Big Picture",
            _ => b.Action.ToString()
        };
    }

    public static string ActionLabel(HotkeyAction action) => action switch
    {
        HotkeyAction.Resolution => "Changer la résolution",
        HotkeyAction.Frequency => "Changer la fréquence (Hz)",
        HotkeyAction.ColorPreset => "Appliquer un préréglage de couleurs",
        HotkeyAction.ToggleCrosshair => "Crosshair on / off",
        HotkeyAction.ToggleWidgets => "Afficher / masquer les widgets",
        HotkeyAction.ConfirmDisplay => "Valider le changement d'affichage",
        HotkeyAction.ToggleFpsOverlay => "Overlay FPS on / off",
        HotkeyAction.OpenApp => "Ouvrir l'appli",
        HotkeyAction.Screenshot => "Capture d'écran",
        HotkeyAction.SaveReplay => "Clip des 30 dernières secondes",
        HotkeyAction.BigPicture => "Ouvrir le mode Big Picture",
        _ => action.ToString()
    };
}

/// <summary>
/// Enregistre les raccourcis auprès de Windows (RegisterHotKey) via une petite fenêtre invisible.
/// Ils marchent partout, même en jeu, et n'envoient aucune touche au jeu.
/// </summary>
public sealed class HotkeyManager : IDisposable
{
    private readonly HwndSource _source;
    private readonly Dictionary<int, HotkeyBinding> _registered = new();
    private int _nextId = 1;

    public event Action<HotkeyBinding>? Pressed;

    public HotkeyManager()
    {
        var parameters = new HwndSourceParameters("BureautiqueHotkeys")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0,
            ParentWindow = new IntPtr(-3) // fenêtre « message seulement », jamais visible
        };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
    }

    /// <summary>Remplace tous les raccourcis. Renvoie ceux que Windows a refusés (déjà pris).</summary>
    public List<HotkeyBinding> RegisterAll(IEnumerable<HotkeyBinding> bindings)
    {
        UnregisterAll();
        var failed = new List<HotkeyBinding>();
        foreach (var b in bindings)
        {
            if (b.Key == 0) continue;
            int id = _nextId++;
            if (Native.RegisterHotKey(_source.Handle, id, b.Modifiers | Native.MOD_NOREPEAT, b.Key))
                _registered[id] = b;
            else
                failed.Add(b);
        }
        return failed;
    }

    public void UnregisterAll()
    {
        foreach (int id in _registered.Keys) Native.UnregisterHotKey(_source.Handle, id);
        _registered.Clear();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_HOTKEY && _registered.TryGetValue(wParam.ToInt32(), out var binding))
        {
            // On sort du message Windows avant d'agir (une action peut ouvrir une fenêtre).
            _source.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() => Pressed?.Invoke(binding)));
            handled = true;
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        UnregisterAll();
        _source.Dispose();
    }
}
