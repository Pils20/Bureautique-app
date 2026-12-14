using System;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;
using DrawingImage = System.Drawing.Image;
using FrameDimension = System.Drawing.Imaging.FrameDimension;
using GdiPixelFormat = System.Drawing.Imaging.PixelFormat;

namespace BureautiqueApp;

/// <summary>
/// Lit un GIF (ou une image fixe) et donne ses images une par une, prêtes pour WPF.
/// GDI+ (System.Drawing) s'occupe de bien « assembler » chaque image du GIF.
/// Les images sont gardées en mémoire si le GIF n'est pas trop gros, sinon recalculées à la volée.
/// </summary>
internal sealed class GifFrames : IDisposable
{
    private const long CacheBudgetBytes = 128L * 1024 * 1024; // 128 Mo max par widget

    private readonly MemoryStream _stream;
    private readonly DrawingImage _image;
    private readonly BitmapSource?[] _cache;
    private readonly int[] _delaysMs;
    private readonly bool _cacheAll;
    private readonly int _frameWidth, _frameHeight;   // taille réelle des images gardées (réduite si le GIF est très grand)

    public int Width => _image.Width;
    public int Height => _image.Height;
    public int Count => _cache.Length;

    private GifFrames(MemoryStream stream, DrawingImage image, int maxSide)
    {
        _stream = stream;
        _image = image;

        // Inutile de garder en mémoire une image plus grande que ce qui sera affiché.
        double ratio = maxSide > 0 ? Math.Min(1.0, (double)maxSide / Math.Max(image.Width, image.Height)) : 1.0;
        _frameWidth = Math.Max(1, (int)Math.Round(image.Width * ratio));
        _frameHeight = Math.Max(1, (int)Math.Round(image.Height * ratio));

        bool animated = image.FrameDimensionsList.Contains(FrameDimension.Time.Guid);
        int count = animated ? image.GetFrameCount(FrameDimension.Time) : 1;
        _cache = new BitmapSource?[count];
        _delaysMs = ReadDelays(image, count);
        _cacheAll = (long)_frameWidth * _frameHeight * 4 * count <= CacheBudgetBytes;
    }

    /// <param name="maxSide">Plus grand côté (en pixels) des images gardées ; 0 = taille d'origine.</param>
    public static GifFrames? Load(string path, int maxSide = 0)
    {
        try
        {
            // Copie en mémoire : le fichier n'est pas bloqué sur le disque.
            var stream = new MemoryStream(File.ReadAllBytes(path));
            var image = DrawingImage.FromStream(stream);
            return new GifFrames(stream, image, maxSide);
        }
        catch
        {
            return null;
        }
    }

    public int Delay(int index) => _delaysMs[index];

    public BitmapSource GetFrame(int index)
    {
        if (_cache[index] is { } cached) return cached;

        if (Count > 1) _image.SelectActiveFrame(FrameDimension.Time, index);
        var frame = ToBitmapSource(_image, _frameWidth, _frameHeight);
        if (_cacheAll) _cache[index] = frame;
        return frame;
    }

    private static BitmapSource ToBitmapSource(DrawingImage image, int width, int height)
    {
        using var bitmap = new System.Drawing.Bitmap(width, height, GdiPixelFormat.Format32bppPArgb);
        using (var g = System.Drawing.Graphics.FromImage(bitmap))
        {
            g.Clear(System.Drawing.Color.Transparent);
            if (width != image.Width || height != image.Height)
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            }
            g.DrawImage(image, 0, 0, width, height);
        }

        var rect = new System.Drawing.Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(rect, System.Drawing.Imaging.ImageLockMode.ReadOnly, GdiPixelFormat.Format32bppPArgb);
        try
        {
            var source = BitmapSource.Create(bitmap.Width, bitmap.Height, 96, 96,
                System.Windows.Media.PixelFormats.Pbgra32, null, data.Scan0, data.Stride * bitmap.Height, data.Stride);
            source.Freeze();
            return source;
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    /// <summary>Durée de chaque image du GIF (stockée en centièmes de seconde).</summary>
    private static int[] ReadDelays(DrawingImage image, int count)
    {
        var delays = Enumerable.Repeat(100, count).ToArray();
        try
        {
            var item = image.GetPropertyItem(0x5100);
            if (item?.Value != null)
            {
                for (int i = 0; i < count && i * 4 + 3 < item.Value.Length; i++)
                {
                    int hundredths = BitConverter.ToInt32(item.Value, i * 4);
                    delays[i] = hundredths <= 1 ? 100 : hundredths * 10; // comme les navigateurs
                }
            }
        }
        catch
        {
            // Pas d'info de durée : 10 images par seconde.
        }
        return delays;
    }

    public void Dispose()
    {
        _image.Dispose();
        _stream.Dispose();
    }
}
