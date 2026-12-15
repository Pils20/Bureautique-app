using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace BureautiqueApp.PcTools;

/// <summary>
/// Grandes icônes (256 px quand l'appli en a) et jaquettes, chargées sur un fil à part
/// pour que le défilement reste fluide. Mises en cache pour toute la session.
/// </summary>
public static class ShellIcons
{
    private static readonly ConcurrentDictionary<string, ImageSource?> s_cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly BlockingCollection<(string Path, bool Cover, Dispatcher Dispatcher, Action<ImageSource?> Done)> s_queue = new();
    private static Thread? s_thread;

    /// <summary>Demande une icône (ou une jaquette si cover = true). Le rappel arrive sur le fil de l'interface.</summary>
    public static void Request(string path, bool cover, Action<ImageSource?> done)
    {
        string key = (cover ? "cover|" : "icon|") + path;
        if (s_cache.TryGetValue(key, out var cached)) { done(cached); return; }
        EnsureThread();
        s_queue.Add((path, cover, Dispatcher.CurrentDispatcher, done));
    }

    private static void EnsureThread()
    {
        if (s_thread != null) return;
        s_thread = new Thread(Work) { IsBackground = true, Name = "BigPicture icons", Priority = ThreadPriority.BelowNormal };
        s_thread.SetApartmentState(ApartmentState.STA);   // l'API des icônes du Shell le demande
        s_thread.Start();
    }

    private static void Work()
    {
        foreach (var (path, cover, dispatcher, done) in s_queue.GetConsumingEnumerable())
        {
            string key = (cover ? "cover|" : "icon|") + path;
            if (!s_cache.TryGetValue(key, out var image))
            {
                try { image = cover ? LoadCover(path) : LoadIcon(path); } catch { image = null; }
                s_cache[key] = image;
            }
            dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => done(image)));
        }
    }

    private static ImageSource? LoadCover(string path)
    {
        if (!File.Exists(path)) return null;
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = new Uri(path);
        image.DecodePixelWidth = 360;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private static ImageSource? LoadIcon(string path)
    {
        var info = new SHFILEINFO();
        IntPtr ok = SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), SHGFI_SYSICONINDEX);
        if (ok == IntPtr.Zero) return null;

        // Icône géante (256 px) ; si l'appli n'en a pas, Windows met une petite icône dans un coin : on prend alors la 48 px.
        var jumbo = FromImageList(SHIL_JUMBO, info.iIcon);
        if (jumbo != null && HasPixelsOutside(jumbo, 64)) return jumbo;
        return FromImageList(SHIL_EXTRALARGE, info.iIcon) ?? jumbo;
    }

    private static BitmapSource? FromImageList(int size, int index)
    {
        var iid = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");
        if (SHGetImageList(size, ref iid, out IImageList? list) != 0 || list == null) return null;
        try
        {
            IntPtr icon = IntPtr.Zero;
            if (list.GetIcon(index, ILD_TRANSPARENT, ref icon) != 0 || icon == IntPtr.Zero) return null;
            try
            {
                var source = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return source;
            }
            finally { DestroyIcon(icon); }
        }
        finally { Marshal.ReleaseComObject(list); }
    }

    private static bool HasPixelsOutside(BitmapSource image, int limit)
    {
        if (image.PixelWidth <= limit) return false;
        var converted = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        int w = converted.PixelWidth, h = converted.PixelHeight;
        var pixels = new byte[w * h * 4];
        converted.CopyPixels(pixels, w * 4, 0);
        for (int y = 0; y < h; y += 2)
            for (int x = (y < limit ? limit : 0); x < w; x += 2)
                if (pixels[(y * w + x) * 4 + 3] > 8) return true;
        return false;
    }

    // ----- API Windows -----

    private const uint SHGFI_SYSICONINDEX = 0x4000;
    private const int SHIL_EXTRALARGE = 2;   // 48 px
    private const int SHIL_JUMBO = 4;        // 256 px
    private const int ILD_TRANSPARENT = 1;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string path, uint attributes, ref SHFILEINFO info, uint size, uint flags);

    [DllImport("shell32.dll", EntryPoint = "#727")]
    private static extern int SHGetImageList(int list, ref Guid iid, out IImageList? imageList);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);

    // Seule GetIcon est utilisée : les méthodes d'avant servent à garder le bon ordre de l'interface COM.
    [ComImport, Guid("46EB5926-582E-4017-9FDF-E8998DAA0950"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IImageList
    {
        [PreserveSig] int Add(IntPtr image, IntPtr mask, ref int index);
        [PreserveSig] int ReplaceIcon(int i, IntPtr icon, ref int index);
        [PreserveSig] int SetOverlayImage(int image, int overlay);
        [PreserveSig] int Replace(int i, IntPtr image, IntPtr mask);
        [PreserveSig] int AddMasked(IntPtr image, int mask, ref int index);
        [PreserveSig] int Draw(IntPtr parameters);
        [PreserveSig] int Remove(int i);
        [PreserveSig] int GetIcon(int i, int flags, ref IntPtr icon);
    }
}
