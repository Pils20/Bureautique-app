using System;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace BureautiqueApp;

/// <summary>
/// Test de débit (comme speedtest) avec les serveurs de Cloudflare : on télécharge puis on envoie
/// des données pendant quelques secondes et on mesure la vitesse. Uniquement quand tu cliques.
/// </summary>
public static class SpeedTest
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    /// <param name="progress">Avancement : (étape, débit en cours en Mb/s).</param>
    public static async Task<(double DownMbps, double UpMbps)> RunAsync(IProgress<(string Step, double Mbps)> progress, CancellationToken token)
    {
        double down = await Measure(download: true, TimeSpan.FromSeconds(8), progress, token);
        double up = await Measure(download: false, TimeSpan.FromSeconds(6), progress, token);
        return (down, up);
    }

    private static async Task<double> Measure(bool download, TimeSpan duration, IProgress<(string, double)> progress, CancellationToken token)
    {
        long bytes = 0;
        var watch = Stopwatch.StartNew();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        stop.CancelAfter(duration);
        var payload = new byte[4 * 1024 * 1024];
        Random.Shared.NextBytes(payload);

        async Task Worker()
        {
            var buffer = new byte[81920];
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    if (download)
                    {
                        using var response = await Http.GetAsync("https://speed.cloudflare.com/__down?bytes=50000000",
                            HttpCompletionOption.ResponseHeadersRead, stop.Token);
                        await using var stream = await response.Content.ReadAsStreamAsync(stop.Token);
                        int read;
                        while ((read = await stream.ReadAsync(buffer, stop.Token)) > 0) Interlocked.Add(ref bytes, read);
                    }
                    else
                    {
                        using var content = new ByteArrayContent(payload);
                        using var response = await Http.PostAsync("https://speed.cloudflare.com/__up", content, stop.Token);
                        Interlocked.Add(ref bytes, payload.Length);
                    }
                }
                catch
                {
                    if (stop.IsCancellationRequested) break;
                    await Task.Delay(200);
                }
            }
        }

        // 4 connexions en parallèle (une seule ne suffit pas à remplir la fibre).
        var workers = Enumerable.Range(0, 4).Select(_ => Worker()).ToArray();
        while (!stop.IsCancellationRequested)
        {
            await Task.Delay(250);
            double mbps = Interlocked.Read(ref bytes) * 8 / Math.Max(0.1, watch.Elapsed.TotalSeconds) / 1e6;
            progress.Report((download ? "Réception" : "Envoi", mbps));
        }
        await Task.WhenAll(workers);
        return Interlocked.Read(ref bytes) * 8 / watch.Elapsed.TotalSeconds / 1e6;
    }
}
