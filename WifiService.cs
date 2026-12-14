using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace BureautiqueApp;

/// <summary>La connexion Wi-Fi actuelle (null si le PC est en Ethernet ou si Windows refuse l'accès).</summary>
public sealed record WifiLink(
    string Ssid, string Bssid, int SignalPercent, int? RssiDbm, int Channel, string Band,
    string Standard, double RxMbps, double TxMbps, string Security);

/// <summary>Un réseau Wi-Fi capté autour (pour voir si ton canal est encombré).</summary>
public sealed record WifiNeighbor(string Ssid, string Bssid, int RssiDbm, int SignalPercent, int Channel, string Band);

/// <summary>La carte réseau utilisée pour Internet.</summary>
public sealed record AdapterInfo(
    string Name, string Description, bool IsWifi, string Mac, string? Ipv4, int PrefixLength,
    string? Gateway, string[] Dns, long LinkSpeedBps, long BytesReceived, long BytesSent);

/// <summary>Un appareil vu sur ton réseau local.</summary>
public sealed record LanDevice(string Ip, string Mac, string Name, string Kind, long? PingMs);

/// <summary>
/// Tout ce qu'on peut savoir du Wi-Fi / du réseau sans rien installer :
/// API Wi-Fi de Windows (signal, canal, débit), infos de la carte réseau, table des voisins (ARP).
/// Rien ici n'agit sur les autres appareils du réseau : on ne fait que lire, et « pinguer » (comme ping.exe).
/// </summary>
public static class WifiService
{
    /// <summary>Vrai si Windows a refusé l'accès aux infos Wi-Fi (Windows 11 : réglage « Localisation »).</summary>
    public static bool LocationBlocked { get; private set; }

    // =====================================================================
    //  Carte réseau active
    // =====================================================================

    public static AdapterInfo? GetActiveAdapter()
    {
        try
        {
            var candidates = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                .Select(n => (Nic: n, Props: n.GetIPProperties()))
                .Where(x => x.Props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
                .ToList();
            // On préfère le Wi-Fi s'il est connecté, sinon la carte qui a une passerelle (box).
            var chosen = candidates.FirstOrDefault(x => x.Nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211);
            if (chosen.Nic == null) chosen = candidates.FirstOrDefault();
            if (chosen.Nic == null) return null;

            var nic = chosen.Nic;
            var props = chosen.Props;
            var unicast = props.UnicastAddresses.FirstOrDefault(u => u.Address.AddressFamily == AddressFamily.InterNetwork);
            var gateway = props.GatewayAddresses.Select(g => g.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
            var stats = nic.GetIPStatistics();
            string mac = string.Join(":", nic.GetPhysicalAddress().GetAddressBytes().Select(b => b.ToString("X2")));
            return new AdapterInfo(
                nic.Name, nic.Description, nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211, mac,
                unicast?.Address.ToString(), unicast?.PrefixLength ?? 24, gateway?.ToString(),
                props.DnsAddresses.Where(d => d.AddressFamily == AddressFamily.InterNetwork).Select(d => d.ToString()).ToArray(),
                nic.Speed, stats.BytesReceived, stats.BytesSent);
        }
        catch
        {
            return null;
        }
    }

    // =====================================================================
    //  Wi-Fi (API native de Windows « wlanapi »)
    // =====================================================================

    public static WifiLink? GetLink()
    {
        return WithClient((handle, iface) =>
        {
            int r = WlanQueryInterface(handle, ref iface, 7 /* current_connection */, IntPtr.Zero, out _, out var data, out _);
            if (r == 5) { LocationBlocked = true; return null; }
            if (r != 0) return null;
            LocationBlocked = false;
            try
            {
                if (Marshal.ReadInt32(data, 0) != 1 /* connecté */) return null;
                int ssidLen = Math.Clamp(Marshal.ReadInt32(data, 520), 0, 32);
                var ssidBytes = new byte[ssidLen];
                Marshal.Copy(data + 524, ssidBytes, 0, ssidLen);
                var bssidBytes = new byte[6];
                Marshal.Copy(data + 560, bssidBytes, 0, 6);
                int phy = Marshal.ReadInt32(data, 568);
                int quality = Marshal.ReadInt32(data, 576);
                uint rx = (uint)Marshal.ReadInt32(data, 580), tx = (uint)Marshal.ReadInt32(data, 584);
                int auth = Marshal.ReadInt32(data, 596);

                int channel = 0;
                if (WlanQueryInterface(handle, ref iface, 8 /* channel_number */, IntPtr.Zero, out _, out var ch, out _) == 0)
                {
                    channel = Marshal.ReadInt32(ch);
                    WlanFreeMemory(ch);
                }
                int? rssi = null;
                if (WlanQueryInterface(handle, ref iface, 0x10000102 /* rssi */, IntPtr.Zero, out _, out var rs, out _) == 0)
                {
                    rssi = Marshal.ReadInt32(rs);
                    WlanFreeMemory(rs);
                }

                string bssid = string.Join(":", bssidBytes.Select(b => b.ToString("X2")));
                // Bande : on la déduit du réseau scanné (fréquence) s'il est connu, sinon du numéro de canal.
                var self = LastScan.FirstOrDefault(n => n.Bssid == bssid);
                string band = self?.Band ?? (channel > 14 ? "5 GHz" : "2,4 GHz");
                return new WifiLink(Encoding.UTF8.GetString(ssidBytes), bssid, quality, rssi, channel, band,
                    PhyName(phy), rx / 1000.0, tx / 1000.0, AuthName(auth));
            }
            finally
            {
                WlanFreeMemory(data);
            }
        });
    }

    public static IReadOnlyList<WifiNeighbor> LastScan { get; private set; } = Array.Empty<WifiNeighbor>();

    /// <summary>Demande à la carte de re-scanner (résultat disponible ~4 s après avec GetNeighbors).</summary>
    public static void RequestScan() => WithClient<object?>((handle, iface) =>
    {
        WlanScan(handle, ref iface, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        return null;
    });

    public static IReadOnlyList<WifiNeighbor> GetNeighbors()
    {
        var list = WithClient((handle, iface) =>
        {
            int r = WlanGetNetworkBssList(handle, ref iface, IntPtr.Zero, 3 /* tous */, false, IntPtr.Zero, out var bss);
            if (r == 5) { LocationBlocked = true; return null; }
            if (r != 0) return null;
            try
            {
                int count = Marshal.ReadInt32(bss, 4);
                var result = new List<WifiNeighbor>();
                for (int i = 0; i < count; i++)
                {
                    IntPtr e = bss + 8 + i * 360;
                    int len = Math.Clamp(Marshal.ReadInt32(e, 0), 0, 32);
                    var ssid = new byte[len];
                    Marshal.Copy(e + 4, ssid, 0, len);
                    var mac = new byte[6];
                    Marshal.Copy(e + 40, mac, 0, 6);
                    int rssi = Marshal.ReadInt32(e, 56);
                    int quality = Marshal.ReadInt32(e, 60);
                    uint freqKhz = (uint)Marshal.ReadInt32(e, 92);
                    var (channel, band) = ChannelFromFrequency(freqKhz / 1000);
                    string name = len == 0 ? "(réseau masqué)" : Encoding.UTF8.GetString(ssid);
                    result.Add(new WifiNeighbor(name, string.Join(":", mac.Select(b => b.ToString("X2"))), rssi, quality, channel, band));
                }
                return result.OrderByDescending(n => n.RssiDbm).ToList();
            }
            finally
            {
                WlanFreeMemory(bss);
            }
        });
        if (list != null) LastScan = list;
        return LastScan;
    }

    public static (int Channel, string Band) ChannelFromFrequency(uint mhz)
    {
        if (mhz == 2484) return (14, "2,4 GHz");
        if (mhz >= 2400 && mhz < 2500) return ((int)(mhz - 2407) / 5, "2,4 GHz");
        if (mhz >= 5925) return ((int)(mhz - 5950) / 5, "6 GHz");
        if (mhz >= 5000) return ((int)(mhz - 5000) / 5, "5 GHz");
        return (0, "?");
    }

    private static string PhyName(int phy) => phy switch
    {
        4 => "Wi-Fi 1/2 (802.11a/b)", 5 => "Wi-Fi 1 (802.11b)", 6 => "Wi-Fi 3 (802.11g)",
        7 => "Wi-Fi 4 (802.11n)", 8 => "Wi-Fi 5 (802.11ac)", 9 => "802.11ad",
        10 => "Wi-Fi 6 (802.11ax)", 11 => "Wi-Fi 7 (802.11be)", _ => "Wi-Fi"
    };

    private static string AuthName(int auth) => auth switch
    {
        1 => "Ouvert (aucun mot de passe)", 2 => "WEP (obsolète)", 3 => "WPA Entreprise", 4 => "WPA",
        6 => "WPA2 Entreprise", 7 => "WPA2", 8 => "WPA3 Entreprise", 9 => "WPA3", 10 => "WPA3", _ => "WPA2/WPA3"
    };

    private static T? WithClient<T>(Func<IntPtr, Guid, T?> action)
    {
        IntPtr handle = IntPtr.Zero, list = IntPtr.Zero;
        try
        {
            if (WlanOpenHandle(2, IntPtr.Zero, out _, out handle) != 0) return default;
            if (WlanEnumInterfaces(handle, IntPtr.Zero, out list) != 0) return default;
            int count = Marshal.ReadInt32(list, 0);
            if (count == 0) return default;
            // WLAN_INTERFACE_INFO : Guid (16) + description (512) + état (4) = 532 octets.
            for (int i = 0; i < count; i++)
            {
                IntPtr info = list + 8 + i * 532;
                var guid = Marshal.PtrToStructure<Guid>(info);
                int state = Marshal.ReadInt32(info, 16 + 512);
                if (state == 1 || i == count - 1) return action(handle, guid); // carte connectée en priorité
            }
            return default;
        }
        catch
        {
            return default;
        }
        finally
        {
            if (list != IntPtr.Zero) WlanFreeMemory(list);
            if (handle != IntPtr.Zero) WlanCloseHandle(handle, IntPtr.Zero);
        }
    }

    /// <summary>Ouvre la page Windows « Localisation » (nécessaire pour lire le Wi-Fi sur Windows 11).</summary>
    public static void OpenLocationSettings()
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:privacy-location") { UseShellExecute = true }); }
        catch { }
    }

    // =====================================================================
    //  Analyse : qualité + conseils
    // =====================================================================

    /// <summary>Encombrement de chaque canal : combien de réseaux voisins le partagent (2,4 GHz : canaux qui se chevauchent).</summary>
    public static Dictionary<int, double> ChannelLoad(IEnumerable<WifiNeighbor> networks, string band)
    {
        var load = new Dictionary<int, double>();
        var channels = band == "2,4 GHz" ? Enumerable.Range(1, 13) : networks.Where(n => n.Band == band).Select(n => n.Channel).Distinct();
        foreach (int c in channels)
        {
            double sum = 0;
            foreach (var n in networks.Where(n => n.Band == band))
            {
                int distance = Math.Abs(n.Channel - c);
                bool overlap = band == "2,4 GHz" ? distance < 5 : distance == 0;
                if (!overlap) continue;
                double strength = Math.Clamp((n.RssiDbm + 95) / 45.0, 0.1, 1); // un réseau fort gêne plus
                sum += strength * (band == "2,4 GHz" ? 1 - distance * 0.18 : 1);
            }
            load[c] = sum;
        }
        return load;
    }

    /// <summary>Le meilleur canal libre à conseiller (2,4 GHz : 1, 6 ou 11 uniquement).</summary>
    public static int? BestChannel(IEnumerable<WifiNeighbor> networks, string band, string? ownBssid)
    {
        var others = networks.Where(n => n.Bssid != ownBssid).ToList();
        var load = ChannelLoad(others, band);
        if (band == "2,4 GHz")
            return new[] { 1, 6, 11 }.OrderBy(c => load.TryGetValue(c, out var l) ? l : 0).First();
        var used = others.Where(n => n.Band == band).Select(n => n.Channel).ToHashSet();
        int[] candidates = band == "5 GHz" ? new[] { 36, 40, 44, 48, 52, 56, 60, 64, 100, 104, 108, 112, 116, 120, 124, 128, 132, 136, 140 } : new[] { 5, 21, 37, 53, 69, 85 };
        return candidates.FirstOrDefault(c => !used.Contains(c)) is int free && free > 0 ? free : null;
    }

    // =====================================================================
    //  Appareils du réseau local
    // =====================================================================

    /// <summary>
    /// Liste les appareils connectés : on « pingue » une fois chaque adresse du réseau (inoffensif),
    /// puis on lit la table ARP de Windows (adresse IP ↔ adresse matérielle) et les noms quand ils existent.
    /// </summary>
    public static async Task<List<LanDevice>> ScanDevicesAsync(AdapterInfo adapter)
    {
        var devices = new Dictionary<string, LanDevice>();
        if (adapter.Ipv4 == null) return new List<LanDevice>();

        var own = IPAddress.Parse(adapter.Ipv4).GetAddressBytes();
        int prefix = Math.Max(adapter.PrefixLength, 24); // on se limite à 254 adresses
        uint mask = prefix >= 32 ? 0xFFFFFFFF : ~(0xFFFFFFFFu >> prefix);
        uint baseIp = (BytesToUInt(own) & mask);
        int hosts = (int)Math.Min(254, (~mask) - 1);

        var pings = new Dictionary<string, long?>();
        var tasks = new List<Task>();
        for (int i = 1; i <= hosts; i++)
        {
            var ip = UIntToIp(baseIp + (uint)i);
            tasks.Add(Task.Run(async () =>
            {
                try
                {
                    using var ping = new Ping();
                    var reply = await ping.SendPingAsync(ip, 600);
                    if (reply.Status == IPStatus.Success)
                        lock (pings) pings[ip.ToString()] = reply.RoundtripTime;
                }
                catch { }
            }));
        }
        await Task.WhenAll(tasks);

        foreach (var (ip, mac) in ReadArpTable())
        {
            var address = IPAddress.Parse(ip);
            if ((BytesToUInt(address.GetAddressBytes()) & mask) != baseIp) continue;
            if (ip.EndsWith(".255")) continue;
            pings.TryGetValue(ip, out var ms);
            devices[ip] = new LanDevice(ip, mac, "", ip == adapter.Gateway ? "Box / routeur" : "Appareil", ms);
        }
        foreach (var (ip, ms) in pings)
            if (!devices.ContainsKey(ip))
                devices[ip] = new LanDevice(ip, "", "", ip == adapter.Gateway ? "Box / routeur" : "Appareil", ms);
        devices[adapter.Ipv4] = new LanDevice(adapter.Ipv4, adapter.Mac, Environment.MachineName, "Ce PC", 0);

        // Noms (quand l'appareil en annonce un) : en parallèle, 1,5 s maximum.
        var named = await Task.WhenAll(devices.Values.Select(async d =>
        {
            if (d.Kind == "Ce PC") return d;
            try
            {
                var lookup = Dns.GetHostEntryAsync(d.Ip);
                if (await Task.WhenAny(lookup, Task.Delay(1500)) == lookup && lookup.Result.HostName != d.Ip)
                    return d with { Name = lookup.Result.HostName.Split('.')[0] };
            }
            catch { }
            return d;
        }));

        bool RandomMac(string mac) => mac.Length >= 2 && "26AE".Contains(mac[1]); // adresse « privée » (téléphones)
        return named
            .Select(d => d.Name.Length == 0 && d.Kind == "Appareil" && RandomMac(d.Mac) ? d with { Name = "Téléphone / tablette (adresse privée)" } : d)
            .OrderBy(d => BytesToUInt(IPAddress.Parse(d.Ip).GetAddressBytes()))
            .ToList();
    }

    private static uint BytesToUInt(byte[] b) => (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]);
    private static IPAddress UIntToIp(uint v) => new(new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v });

    private static List<(string Ip, string Mac)> ReadArpTable()
    {
        var result = new List<(string, string)>();
        int size = 0;
        GetIpNetTable(IntPtr.Zero, ref size, false);
        if (size <= 0) return result;
        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (GetIpNetTable(buffer, ref size, true) != 0) return result;
            int count = Marshal.ReadInt32(buffer);
            for (int i = 0; i < count; i++)
            {
                // MIB_IPNETROW : index (4), longueur MAC (4), MAC (8), adresse (4), type (4) = 24 octets
                IntPtr row = buffer + 4 + i * 24;
                int macLen = Math.Clamp(Marshal.ReadInt32(row, 4), 0, 8);
                var mac = new byte[macLen];
                Marshal.Copy(row + 8, mac, 0, macLen);
                var ip = new IPAddress(BitConverter.GetBytes(Marshal.ReadInt32(row, 16)));
                int type = Marshal.ReadInt32(row, 20);
                if (type == 2 /* invalide */ || macLen == 0 || mac.All(b => b == 0) || mac.All(b => b == 0xFF)) continue;
                result.Add((ip.ToString(), string.Join(":", mac.Select(b => b.ToString("X2")))));
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
        return result;
    }

    // =====================================================================
    //  Optimisation (uniquement sur CE PC)
    // =====================================================================

    /// <summary>Vide le cache DNS de Windows (comme « ipconfig /flushdns »), sans droits admin.</summary>
    public static bool FlushDns()
    {
        try { return DnsFlushResolverCache(); }
        catch { return false; }
    }

    /// <summary>Carte Wi-Fi en « performances maximales » (pas de mise en veille de la carte entre deux paquets).</summary>
    public static bool WifiMaxPerformance()
    {
        const string sub = "19cbb8fa-5279-450e-9fac-8a3d5fedd0c1", setting = "12bbebe6-58d6-4636-95bb-3217ef867c1a";
        return Run("powercfg", $"/setacvalueindex SCHEME_CURRENT {sub} {setting} 0") &
               Run("powercfg", $"/setdcvalueindex SCHEME_CURRENT {sub} {setting} 0") &
               Run("powercfg", "/setactive SCHEME_CURRENT");
    }

    /// <summary>
    /// Actions qui demandent l'accord admin (une seule fenêtre Windows pour tout) :
    /// vider le cache ARP / NetBIOS et couper l'envoi des mises à jour Windows vers d'autres PC sur Internet.
    /// </summary>
    public static bool RunAdminCleanup(bool arp, bool deliveryOptimization)
    {
        var commands = new List<string>();
        if (arp)
        {
            commands.Add("netsh interface ip delete arpcache");
            commands.Add("nbtstat -R");
        }
        if (deliveryOptimization)
            commands.Add(@"reg add 'HKU\S-1-5-20\Software\Microsoft\Windows\CurrentVersion\DeliveryOptimization\Settings' /v DownloadMode /t REG_DWORD /d 0 /f");
        if (commands.Count == 0) return true;
        try
        {
            var p = Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -WindowStyle Hidden -Command \"" + string.Join("; ", commands) + "\"",
                Verb = "runas", UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden
            });
            p?.WaitForExit(20000);
            return p?.ExitCode == 0;
        }
        catch
        {
            return false; // accord refusé
        }
    }

    /// <summary>Redemande une adresse IP à la box (coupe CE PC 2-3 secondes, personne d'autre).</summary>
    public static bool RenewIp(string adapterName) =>
        Run("ipconfig", $"/release \"{adapterName}\"", 15000) & Run("ipconfig", $"/renew \"{adapterName}\"", 30000);

    private static bool Run(string exe, string args, int timeout = 10000)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(exe, args) { CreateNoWindow = true, UseShellExecute = false });
            if (p == null) return false;
            p.WaitForExit(timeout);
            return p.HasExited && p.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    // =====================================================================
    //  Interop
    // =====================================================================

    [DllImport("wlanapi.dll")] private static extern int WlanOpenHandle(int version, IntPtr reserved, out int negotiated, out IntPtr handle);
    [DllImport("wlanapi.dll")] private static extern int WlanCloseHandle(IntPtr handle, IntPtr reserved);
    [DllImport("wlanapi.dll")] private static extern int WlanEnumInterfaces(IntPtr handle, IntPtr reserved, out IntPtr list);
    [DllImport("wlanapi.dll")] private static extern void WlanFreeMemory(IntPtr memory);
    [DllImport("wlanapi.dll")]
    private static extern int WlanQueryInterface(IntPtr handle, ref Guid iface, int opcode, IntPtr reserved,
                                                 out int dataSize, out IntPtr data, out int valueType);
    [DllImport("wlanapi.dll")]
    private static extern int WlanGetNetworkBssList(IntPtr handle, ref Guid iface, IntPtr ssid, int bssType,
                                                    [MarshalAs(UnmanagedType.Bool)] bool securityEnabled, IntPtr reserved, out IntPtr list);
    [DllImport("wlanapi.dll")] private static extern int WlanScan(IntPtr handle, ref Guid iface, IntPtr ssid, IntPtr ie, IntPtr reserved);
    [DllImport("iphlpapi.dll")] private static extern int GetIpNetTable(IntPtr table, ref int size, bool sort);
    [DllImport("dnsapi.dll")] private static extern bool DnsFlushResolverCache();
}
