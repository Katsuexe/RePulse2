using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace WebOsTv
{
    public static class DiscoveryService
    {
        private static readonly HttpClient _httpClient = new HttpClient();

        public static async Task<HashSet<string>> DiscoverAsync(
            string service = "urn:schemas-upnp-org:device:MediaRenderer:1",
            string? keyword = "LG",
            bool hosts = true,
            int retries = 3,
            int timeoutSeconds = 5,
            int mx = 3)
        {
            var locations = new HashSet<string>();
            var seen = new HashSet<string>();

            var multicastAddr = IPAddress.Parse("239.255.255.250");
            var multicastPort = 1900;
            var endPoint = new IPEndPoint(multicastAddr, multicastPort);

            var message = string.Join("\r\n", new[]
            {
                "M-SEARCH * HTTP/1.1",
                $"HOST: 239.255.255.250:1900",
                "MAN: \"ssdp:discover\"",
                $"ST: {service}",
                $"MX: {mx}",
                "", ""
            });
            var messageBytes = Encoding.ASCII.GetBytes(message);

            // Service propre aux TV LG webOS : répond même si le rendu DLNA ne répond pas
            const string webOsService = "urn:lge-com:service:webos-second-screen:1";
            var webOsBytes = Encoding.ASCII.GetBytes(message.Replace($"ST: {service}", $"ST: {webOsService}"));

            // Récupérer toutes les adresses IPv4 actives locales pour scanner sur chaque interface
            var localIps = GetLocalIPv4Addresses();

            for (int r = 0; r < retries; r++)
            {
                var tasks = new List<Task>();

                foreach (var localIp in localIps)
                {
                    tasks.Add(Task.Run(async () =>
                    {
                        using var udpClient = new UdpClient();
                        udpClient.ExclusiveAddressUse = false;
                        udpClient.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                        udpClient.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 2);
                        udpClient.Client.ReceiveTimeout = timeoutSeconds * 1000;
                        udpClient.Client.Bind(new IPEndPoint(localIp, 0));

                        try
                        {
                            await udpClient.Client.SendToAsync(new ArraySegment<byte>(messageBytes), SocketFlags.None, endPoint);
                            await udpClient.Client.SendToAsync(new ArraySegment<byte>(webOsBytes), SocketFlags.None, endPoint);
                        }
                        catch
                        {
                            return; // Ignorer les erreurs d'envoi sur des interfaces spécifiques
                        }

                        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
                        while (!cts.IsCancellationRequested)
                        {
                            try
                            {
                                var receiveTask = udpClient.ReceiveAsync(cts.Token);
                                var result = await receiveTask;
                                var responseText = Encoding.UTF8.GetString(result.Buffer);
                                var location = ReadLocation(responseText);

                                if (!string.IsNullOrEmpty(location) &&
                                    responseText.Contains(webOsService, StringComparison.OrdinalIgnoreCase))
                                {
                                    // Réponse spécifique LG : aucune autre vérification nécessaire
                                    lock (locations)
                                    {
                                        locations.Add(location);
                                    }
                                }
                                else if (!string.IsNullOrEmpty(location))
                                {
                                    bool isNew;
                                    lock (seen)
                                    {
                                        isNew = seen.Add(location);
                                    }

                                    if (isNew)
                                    {
                                        var isValid = await ValidateLocationAsync(location, keyword, timeoutSeconds);
                                        if (isValid)
                                        {
                                            lock (locations)
                                            {
                                                locations.Add(location);
                                            }
                                        }
                                    }
                                }
                            }
                            catch (OperationCanceledException)
                            {
                                break;
                            }
                            catch (SocketException)
                            {
                                break;
                            }
                            catch (Exception)
                            {
                                // Ignorer les erreurs individuelles de réception
                            }
                        }
                    }));
                }

                await Task.WhenAll(tasks);
            }

            if (hosts)
            {
                var hostnames = new HashSet<string>();
                foreach (var loc in locations)
                {
                    if (Uri.TryCreate(loc, UriKind.Absolute, out var uri))
                    {
                        hostnames.Add(uri.Host);
                    }
                }
                return hostnames;
            }
            return locations;
        }

        private static List<IPAddress> GetLocalIPv4Addresses()
        {
            var ips = new List<IPAddress>();
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus == OperationalStatus.Up &&
                        ni.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    {
                        var ipProps = ni.GetIPProperties();
                        foreach (var addr in ipProps.UnicastAddresses)
                        {
                            if (addr.Address.AddressFamily == AddressFamily.InterNetwork)
                            {
                                ips.Add(addr.Address);
                            }
                        }
                    }
                }
            }
            catch
            {
                // En cas d'erreur de récupération, fallback sur Any (0.0.0.0)
            }

            if (ips.Count == 0)
            {
                ips.Add(IPAddress.Any);
            }
            return ips;
        }

        private static string? ReadLocation(string response)
        {
            var lines = response.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
            foreach (var line in lines)
            {
                var trimmed = line.Trim();
                if (trimmed.StartsWith("location:", StringComparison.OrdinalIgnoreCase))
                {
                    return trimmed.Substring("location:".Length).Trim();
                }
            }
            return null;
        }

        private static async Task<bool> ValidateLocationAsync(string location, string? keyword, int timeoutSeconds)
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
                var response = await _httpClient.GetAsync(location, cts.Token);
                if (!response.IsSuccessStatusCode)
                    return false;

                if (string.IsNullOrEmpty(keyword))
                    return true;

                var content = await response.Content.ReadAsStringAsync(cts.Token);
                return content.Contains(keyword, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }
    }
}