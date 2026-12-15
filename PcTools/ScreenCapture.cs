using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace BureautiqueApp.PcTools;

/// <summary>
/// Captures d'écran (enregistrées dans Images\BlopbLauncher + copiées dans le presse-papiers)
/// et clips des 30 dernières secondes via la Xbox Game Bar de Windows
/// (elle enregistre en continu avec l'encodeur de ta carte graphique, sans coût visible en jeu).
/// </summary>
public static class ScreenCapture
{
    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "BlopbLauncher");

    /// <summary>Dossier des clips de la Game Bar (Vidéos\Captures).</summary>
    public static string ClipsFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Captures");

    /// <summary>Capture l'écran principal. Renvoie le chemin du PNG, ou null.</summary>
    public static string? CapturePrimary()
    {
        try
        {
            var screen = WinForms.Screen.PrimaryScreen;
            if (screen == null) return null;
            var bounds = screen.Bounds;
            using var bitmap = new Drawing.Bitmap(bounds.Width, bounds.Height);
            using (var g = Drawing.Graphics.FromImage(bitmap))
                g.CopyFromScreen(bounds.Location, Drawing.Point.Empty, bounds.Size);

            Directory.CreateDirectory(Folder);
            string path = Path.Combine(Folder, $"Capture {DateTime.Now:yyyy-MM-dd HH-mm-ss}.png");
            bitmap.Save(path, Drawing.Imaging.ImageFormat.Png);
            CopyToClipboard(bitmap);
            return path;
        }
        catch { return null; }
    }

    private static void CopyToClipboard(Drawing.Bitmap bitmap)
    {
        // Le presse-papiers peut être occupé un instant par une autre appli : quelques essais.
        for (int i = 0; i < 5; i++)
        {
            try { WinForms.Clipboard.SetImage(bitmap); return; }
            catch (ExternalException) { Thread.Sleep(60); }
        }
    }

    /// <summary>Outil de capture de zone de Windows (Win+Maj+S).</summary>
    public static void CaptureRegion()
    {
        try { Process.Start(new ProcessStartInfo("ms-screenclip:") { UseShellExecute = true })?.Dispose(); } catch { }
    }

    /// <summary>« Enregistrer les 30 dernières secondes » de la Game Bar = Win+Alt+G.</summary>
    public static void SaveReplay() => SendCombo(0x5B /* Win */, 0x12 /* Alt */, 0x47 /* G */);

    /// <summary>Lance / arrête un enregistrement avec la Game Bar = Win+Alt+R.</summary>
    public static void ToggleRecording() => SendCombo(0x5B, 0x12, 0x52);

    public static void OpenCaptureSettings()
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:gaming-gamedvr") { UseShellExecute = true })?.Dispose(); } catch { }
    }

    /// <summary>Dernières captures et clips (les plus récents d'abord).</summary>
    public static List<FileInfo> Recent(int max)
    {
        var files = new List<FileInfo>();
        foreach (var folder in new[] { Folder, ClipsFolder })
        {
            if (!Directory.Exists(folder)) continue;
            try
            {
                files.AddRange(new DirectoryInfo(folder).EnumerateFiles()
                    .Where(f => f.Extension.ToLowerInvariant() is ".png" or ".jpg" or ".mp4"));
            }
            catch { }
        }
        return files.OrderByDescending(f => f.LastWriteTime).Take(max).ToList();
    }

    private static void SendCombo(params ushort[] keys)
    {
        var inputs = new List<INPUT>();
        foreach (var k in keys) inputs.Add(Key(k, false));
        foreach (var k in keys.Reverse()) inputs.Add(Key(k, true));
        SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
    }

    private static INPUT Key(ushort vk, bool up) => new()
    {
        type = 1,
        U = new InputUnion { ki = new KEYBDINPUT { wVk = vk, dwFlags = up ? 0x2u : 0u } },
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT { public uint type; public InputUnion U; }

    [DllImport("user32.dll")]
    private static extern uint SendInput(uint count, INPUT[] inputs, int size);
}
