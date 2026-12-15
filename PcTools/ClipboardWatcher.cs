using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace BureautiqueApp.PcTools;

public sealed class ClipEntry
{
    public string Text { get; set; } = "";
    public DateTime Time { get; set; } = DateTime.Now;
}

/// <summary>
/// Historique du presse-papiers (texte seulement), même fenêtre fermée.
/// - Garde les 50 derniers textes EN MÉMOIRE uniquement (rien n'est écrit sur le disque, sauf les épinglés).
/// - Ignore ce que les gestionnaires de mots de passe marquent comme « à ne pas garder »
///   (formats ExcludeClipboardContentFromMonitorProcessing / CanIncludeInClipboardHistory).
/// - Désactivé par défaut : c'est toi qui l'actives (Outils → Presse-papiers).
/// </summary>
public static class ClipboardWatcher
{
    public const int Max = 50;
    public static readonly List<ClipEntry> History = new();
    public static event Action? Changed;

    private static HwndSource? _source;
    private static bool _ignoreNext;

    public static bool Running => _source != null;

    public static void Start()
    {
        if (_source != null) return;
        // Fenêtre invisible « message seulement » : elle reçoit l'avis « le presse-papiers a changé ».
        var parameters = new HwndSourceParameters("BlopbClipboard") { ParentWindow = new IntPtr(-3), Width = 0, Height = 0, WindowStyle = 0 };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
        AddClipboardFormatListener(_source.Handle);
    }

    public static void Stop()
    {
        if (_source == null) return;
        RemoveClipboardFormatListener(_source.Handle);
        _source.Dispose();
        _source = null;
        History.Clear();
        Changed?.Invoke();
    }

    /// <summary>Recopie un texte dans le presse-papiers (sans le rajouter en double dans l'historique).</summary>
    public static void Copy(string text)
    {
        _ignoreNext = true;
        try { Clipboard.SetText(text); }
        catch { _ignoreNext = false; }
    }

    private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_CLIPBOARDUPDATE = 0x031D;
        if (msg == WM_CLIPBOARDUPDATE) OnClipboardChanged();
        return IntPtr.Zero;
    }

    private static void OnClipboardChanged()
    {
        if (_ignoreNext) { _ignoreNext = false; return; }
        try
        {
            if (Clipboard.ContainsData("ExcludeClipboardContentFromMonitorProcessing")) return;
            if (Clipboard.GetData("CanIncludeInClipboardHistory") is System.IO.MemoryStream flag && flag.Length >= 4
                && BitConverter.ToInt32(flag.ToArray(), 0) == 0) return;
            if (!Clipboard.ContainsText()) return;
            string text = Clipboard.GetText();
            if (string.IsNullOrWhiteSpace(text) || text.Length > 20000) return;

            History.RemoveAll(e => e.Text == text);
            History.Insert(0, new ClipEntry { Text = text });
            if (History.Count > Max) History.RemoveRange(Max, History.Count - Max);
            Changed?.Invoke();
        }
        catch { /* presse-papiers occupé : on ignore ce changement */ }
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern bool AddClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
}
