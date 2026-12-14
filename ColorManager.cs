using System;
using static BureautiqueApp.Native;

namespace BureautiqueApp;

/// <summary>
/// Règle les couleurs d'un écran avec la « rampe gamma » de Windows :
/// pour chacune des 256 valeurs de rouge, vert et bleu, on dit à la carte graphique
/// quelle valeur afficher à la place.
/// </summary>
public static class ColorManager
{
    public static bool Apply(string device, ColorSettings s)
    {
        var ramp = new RAMP
        {
            Red = new ushort[256],
            Green = new ushort[256],
            Blue = new ushort[256]
        };

        double gamma = s.Gamma / 100.0;
        double contrast = s.Contrast / 100.0;
        double brightness = s.Brightness / 100.0;

        for (int i = 0; i < 256; i++)
        {
            double v = i / 255.0;
            v = Math.Pow(v, 1.0 / gamma);              // gamma : éclaircit / assombrit les tons moyens
            v = (v - 0.5) * contrast + 0.5;            // contraste : écarte les tons du gris moyen
            v += brightness;                           // luminosité : décale tout

            ramp.Red[i] = ToWord(v * s.Red / 100.0);
            ramp.Green[i] = ToWord(v * s.Green / 100.0);
            ramp.Blue[i] = ToWord(v * s.Blue / 100.0);
        }

        IntPtr hdc = CreateDC(device, null, null, IntPtr.Zero);
        if (hdc == IntPtr.Zero) return false;
        try
        {
            return SetDeviceGammaRamp(hdc, ref ramp);
        }
        finally
        {
            DeleteDC(hdc);
        }
    }

    public static bool Reset(string device) => Apply(device, new ColorSettings());

    private static ushort ToWord(double v) => (ushort)(Math.Clamp(v, 0.0, 1.0) * 65535);
}
