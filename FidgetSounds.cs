using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace BureautiqueApp;

public enum FidgetSound
{
    Press,    // bouton enfoncé
    Release,  // bouton relâché
    Switch,   // interrupteur (double « clac »)
    Tick,     // dent d'engrenage
    Detent,   // cran de molette
    Thunk,    // joystick qui touche le bord
    Ball,     // bille (clic profond)
    Snap,     // curseur qui se cale
    Squish,   // slime qu'on attrape / écrase
    Plop,     // slime relâché (petite bulle)
    Splat,    // slime qui tape un bord
    Whoosh    // hand spinner lancé
}

/// <summary>
/// Sons du fidget cube, fabriqués par calcul (pas de fichiers) : petites ondes qui s'éteignent vite
/// + un peu de bruit pour le « clic ». Joués via Windows (PlaySound) : quasi aucune latence.
/// </summary>
public static class FidgetSounds
{
    private const int SampleRate = 44100;
    private const uint SND_ASYNC = 0x1, SND_NODEFAULT = 0x2, SND_MEMORY = 0x4;

    [DllImport("winmm.dll")]
    private static extern bool PlaySound(IntPtr sound, IntPtr module, uint flags);

    public static bool Enabled { get; set; } = true;

    private static readonly Dictionary<FidgetSound, GCHandle> Pinned = new();
    private static readonly Dictionary<FidgetSound, byte[]> Waves = BuildAll();
    private static DateTime _lastPlay = DateTime.MinValue;

    public static void Play(FidgetSound sound)
    {
        if (!Enabled) return;

        // Pas plus d'un son toutes les 12 ms (sinon les « tics » rapides se mangent entre eux).
        var now = DateTime.UtcNow;
        if ((now - _lastPlay).TotalMilliseconds < 12) return;
        _lastPlay = now;

        try
        {
            if (!Pinned.TryGetValue(sound, out var handle))
            {
                // On « épingle » le son en mémoire : Windows le lit pendant qu'on continue.
                handle = GCHandle.Alloc(Waves[sound], GCHandleType.Pinned);
                Pinned[sound] = handle;
            }
            PlaySound(handle.AddrOfPinnedObject(), IntPtr.Zero, SND_ASYNC | SND_NODEFAULT | SND_MEMORY);
        }
        catch
        {
            // Pas de son : tant pis, le cube marche quand même.
        }
    }

    /// <summary>Le fichier WAV d'un son (utile pour tester).</summary>
    public static byte[] GetWave(FidgetSound sound) => Waves[sound];

    // =====================================================================
    //  Fabrication des sons
    // =====================================================================

    private static Dictionary<FidgetSound, byte[]> BuildAll()
    {
        var rng = new Random(7);
        double Noise() => rng.NextDouble() * 2 - 1;
        static double Sin(double f, double t) => Math.Sin(2 * Math.PI * f * t);
        static double Env(double t, double tau) => t < 0 ? 0 : Math.Exp(-t / tau);

        // Un « clic » de base : une note aiguë très courte + un souffle de bruit.
        double Click(double t, double freq, double tau, double noise) =>
            t < 0 ? 0 : Sin(freq, t) * Env(t, tau) + Noise() * noise * Env(t, tau * 0.3);

        return new Dictionary<FidgetSound, byte[]>
        {
            [FidgetSound.Press] = Wav(40, t =>
                0.55 * Click(t, 2600, 0.006, 0.6) + 0.45 * Sin(700, t) * Env(t, 0.012)),
            [FidgetSound.Release] = Wav(25, t =>
                0.4 * Click(t, 3400, 0.004, 0.5), volume: 0.4),
            [FidgetSound.Switch] = Wav(60, t =>
                0.6 * Click(t, 2000, 0.004, 0.7) + 0.45 * Click(t - 0.014, 2400, 0.004, 0.6)
                + 0.25 * Sin(500, t) * Env(t, 0.015)),
            [FidgetSound.Tick] = Wav(14, t =>
                0.5 * Click(t, 4200, 0.0018, 0.6), volume: 0.45),
            [FidgetSound.Detent] = Wav(20, t =>
                0.55 * Click(t, 1800, 0.003, 0.4) + 0.2 * Sin(600, t) * Env(t, 0.005), volume: 0.55),
            [FidgetSound.Thunk] = Wav(80, t =>
                0.7 * Sin(160, t) * Env(t, 0.03) + 0.3 * Click(t, 900, 0.006, 0.3)),
            [FidgetSound.Ball] = Wav(70, t =>
                0.55 * Click(t, 1200, 0.008, 0.5) + 0.45 * Sin(300, t) * Env(t, 0.02)),
            [FidgetSound.Snap] = Wav(35, t =>
                0.65 * Click(t, 2300, 0.004, 0.6) + 0.3 * Sin(450, t) * Env(t, 0.01)),
            // Slime : bruit filtré (très « mouillé ») + une note qui glisse vers le grave.
            [FidgetSound.Squish] = Wav(150, Squelch(rng, 420, 140, 0.045), volume: 0.6),
            [FidgetSound.Splat] = Wav(110, Squelch(rng, 260, 90, 0.03), volume: 0.65),
            [FidgetSound.Plop] = Wav(70, t =>
            {
                double f = 260 + 520 * Math.Exp(-t / 0.012);   // « bloup » : la note monte vite puis retombe
                return Math.Sin(2 * Math.PI * f * t) * Env(t, 0.02);
            }, volume: 0.55),
            [FidgetSound.Whoosh] = Wav(260, Swoosh(rng), volume: 0.35),
        };
    }

    /// <summary>Bruit passé dans un filtre « mouillé » dont la fréquence descend (squish).</summary>
    private static Func<double, double> Squelch(Random rng, double fStart, double fEnd, double tau)
    {
        double low = 0, band = 0;
        return t =>
        {
            double f = fEnd + (fStart - fEnd) * Math.Exp(-t / 0.05);
            double k = 2 * Math.Sin(Math.PI * f / SampleRate);      // filtre à variable d'état
            double input = rng.NextDouble() * 2 - 1;
            low += k * band;
            double high = input - low - 0.25 * band;                 // résonance assez forte
            band += k * high;
            double env = (1 - Math.Exp(-t / 0.004)) * Math.Exp(-t / tau);
            return (band * 3 + Math.Sin(2 * Math.PI * f * 0.5 * t) * 0.4) * env;
        };
    }

    /// <summary>Souffle qui monte puis descend (lancer du spinner).</summary>
    private static Func<double, double> Swoosh(Random rng)
    {
        double low = 0, band = 0;
        return t =>
        {
            double f = 500 + 1800 * Math.Sin(Math.Min(1, t / 0.26) * Math.PI);
            double k = 2 * Math.Sin(Math.PI * f / SampleRate);
            double input = rng.NextDouble() * 2 - 1;
            low += k * band;
            double high = input - low - 0.6 * band;
            band += k * high;
            return band * Math.Sin(Math.Min(1, t / 0.26) * Math.PI);
        };
    }

    /// <summary>Calcule un son (durée en ms, fonction de l'onde) et le met au format WAV 16 bits mono.</summary>
    private static byte[] Wav(double durationMs, Func<double, double> wave, double volume = 0.7)
    {
        int count = (int)(SampleRate * durationMs / 1000);
        var samples = new double[count];
        double peak = 1e-9;
        for (int i = 0; i < count; i++)
        {
            double t = (double)i / SampleRate;
            double fadeIn = Math.Min(1, i / (SampleRate * 0.0005)); // 0,5 ms : évite un « pop »
            double fadeOut = Math.Min(1, (count - i) / (SampleRate * 0.002));
            samples[i] = wave(t) * fadeIn * fadeOut;
            peak = Math.Max(peak, Math.Abs(samples[i]));
        }

        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        int dataSize = count * 2;
        w.Write("RIFF"u8.ToArray()); w.Write(36 + dataSize); w.Write("WAVE"u8.ToArray());
        w.Write("fmt "u8.ToArray()); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(SampleRate); w.Write(SampleRate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8.ToArray()); w.Write(dataSize);
        foreach (double s in samples)
            w.Write((short)Math.Round(s / peak * volume * short.MaxValue)); // volume réglé par son
        w.Flush();
        return ms.ToArray();
    }
}
