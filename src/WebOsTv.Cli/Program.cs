using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WebOsTv;

namespace WebOsTv.Cli
{
    class Program
    {
        static async Task<int> Main(string[] args)
        {
            bool discover = false;
            string? host = null;
            bool secure = false;
            string storePath = Path.Combine(Directory.GetCurrentDirectory(), "pywebostv_store.json");

            string? action = null;
            string? actionValue = null;

            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--discover")
                {
                    discover = true;
                }
                else if (args[i] == "--host" && i + 1 < args.Length)
                {
                    host = args[++i];
                }
                else if (args[i] == "--secure")
                {
                    secure = true;
                }
                else if (args[i] == "--store" && i + 1 < args.Length)
                {
                    storePath = args[++i];
                }
                else if (args[i] == "--help" || args[i] == "-h")
                {
                    PrintHelp();
                    return 0;
                }
                else if (args[i] == "--volume-up" || 
                         args[i] == "--volume-down" || 
                         args[i] == "--mute" || 
                         args[i] == "--unmute" || 
                         args[i] == "--power-off" || 
                         args[i] == "--list-apps")
                {
                    action = args[i];
                }
                else if ((args[i] == "--set-volume" || 
                          args[i] == "--notify" || 
                          args[i] == "--launch" || 
                          args[i] == "--type" || 
                          args[i] == "--button") && i + 1 < args.Length)
                {
                    action = args[i];
                    actionValue = args[++i];
                }
            }

            if (discover)
            {
                await DiscoverTvsAsync(secure);
            }
            else if (host != null)
            {
                if (action != null)
                {
                    await ExecuteControlActionAsync(host, secure, storePath, action, actionValue);
                }
                else
                {
                    await RegisterTvAsync(host, secure, storePath);
                }
            }
            else
            {
                PrintHelp();
            }

            return 0;
        }

        static void PrintHelp()
        {
            Console.WriteLine("Outil CLI de contrôle pour les téléviseurs LG WebOS.");
            Console.WriteLine();
            Console.WriteLine("Options de connexion :");
            Console.WriteLine("  --discover       Découvrir les téléviseurs LG WebOS sur le réseau.");
            Console.WriteLine("  --host <ip>      Adresse IP ou nom d'hôte du téléviseur LG WebOS.");
            Console.WriteLine("  --secure         Utiliser une connexion WebSocket sécurisée (wss).");
            Console.WriteLine("  --store <file>   Fichier JSON de stockage des informations d'enregistrement.");
            Console.WriteLine();
            Console.WriteLine("Commandes de contrôle (nécessitent --host <ip>) :");
            Console.WriteLine("  --volume-up      Augmenter le volume d'un cran.");
            Console.WriteLine("  --volume-down    Diminuer le volume d'un cran.");
            Console.WriteLine("  --set-volume <v> Définir le volume (0-100).");
            Console.WriteLine("  --mute           Activer la sourdine.");
            Console.WriteLine("  --unmute         Désactiver la sourdine.");
            Console.WriteLine("  --power-off      Éteindre la TV.");
            Console.WriteLine("  --notify <msg>   Afficher un message à l'écran.");
            Console.WriteLine("  --list-apps      Lister les applications installées et leurs IDs.");
            Console.WriteLine("  --launch <id>    Lancer une application (ex: netflix, youtube).");
            Console.WriteLine("  --type <texte>   Saisir du texte dans un champ de saisie actif.");
            Console.WriteLine("  --button <nom>   Simuler un bouton de télécommande (ex: LEFT, RIGHT, UP, DOWN, OK, HOME, BACK).");
        }

        static async Task DiscoverTvsAsync(bool secure)
        {
            Console.WriteLine("Recherche des téléviseurs LG WebOS sur le réseau...");
            try
            {
                var hosts = await DiscoveryService.DiscoverAsync(hosts: true);
                if (hosts.Count == 0)
                {
                    Console.WriteLine("Aucun téléviseur trouvé.");
                    return;
                }

                Console.WriteLine("Téléviseurs trouvés :");
                foreach (var h in hosts)
                {
                    var client = new WebOsTvClient(h, secure);
                    Console.WriteLine($"- {client.Url}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Erreur lors de la découverte: {ex.Message}");
            }
        }

        static async Task RegisterTvAsync(string host, bool secure, string storePath)
        {
            var store = LoadStore(storePath);
            using var client = new WebOsTvClient(host, secure);
            Console.WriteLine($"Connexion au téléviseur {host} (secure={secure})...");
            try
            {
                await client.ConnectAsync();
                Console.WriteLine("Connexion établie. Enregistrement en cours...");

                await foreach (var status in client.RegisterAsync(store))
                {
                    if (status == RegistrationStatus.Prompted)
                    {
                        Console.WriteLine("Veuillez accepter la connexion sur la TV.");
                    }
                    else if (status == RegistrationStatus.Registered)
                    {
                        Console.WriteLine("Enregistrement réussi.");
                    }
                }

                SaveStore(storePath, store);
                Console.WriteLine($"Store enregistré dans : {storePath}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Erreur: {ex.Message}");
            }
            finally
            {
                await client.CloseAsync();
            }
        }

        static async Task ExecuteControlActionAsync(string host, bool secure, string storePath, string action, string? actionValue)
        {
            var store = LoadStore(storePath);
            if (!store.ContainsKey("client_key"))
            {
                Console.WriteLine("Erreur: Le téléviseur n'est pas encore associé. Lancez d'abord la commande d'enregistrement sans paramètres de contrôle :");
                Console.WriteLine($"  WebOsTv.Cli.exe --host {host} [--secure] [--store {storePath}]");
                return;
            }

            using var client = new WebOsTvClient(host, secure);
            try
            {
                await client.ConnectAsync();
                
                await foreach (var status in client.RegisterAsync(store))
                {
                    // Association instantanée silencieuse
                }

                var media = new MediaControl(client);
                var system = new SystemControl(client);
                var apps = new ApplicationControl(client);
                var input = new InputControl(client);

                Console.WriteLine($"Exécution de la commande {action} sur {host}...");

                switch (action)
                {
                    case "--volume-up":
                        await media.VolumeUpAsync();
                        break;
                    case "--volume-down":
                        await media.VolumeDownAsync();
                        break;
                    case "--set-volume":
                        if (int.TryParse(actionValue, out var vol))
                        {
                            await media.SetVolumeAsync(vol);
                        }
                        else
                        {
                            Console.WriteLine("Erreur: Le volume doit être un nombre.");
                        }
                        break;
                    case "--mute":
                        await media.MuteAsync(true);
                        break;
                    case "--unmute":
                        await media.MuteAsync(false);
                        break;
                    case "--power-off":
                        await system.PowerOffAsync();
                        break;
                    case "--notify":
                        await system.NotifyAsync(actionValue ?? string.Empty);
                        break;
                    case "--list-apps":
                        var appList = await apps.ListAppsAsync();
                        Console.WriteLine("Applications installées :");
                        foreach (var app in appList)
                        {
                            Console.WriteLine($"- {app.Title} (ID: {app.Id})");
                        }
                        break;
                    case "--launch":
                        var targetApp = new Application(new Dictionary<string, object> { ["id"] = actionValue ?? string.Empty });
                        await apps.LaunchAsync(targetApp);
                        break;
                    case "--type":
                        await input.TypeAsync(actionValue ?? string.Empty);
                        break;
                    case "--button":
                        await input.ConnectInputAsync();
                        try
                        {
                            var btn = (actionValue ?? string.Empty).ToUpperInvariant();
                            switch (btn)
                            {
                                case "LEFT": await input.LeftAsync(); break;
                                case "RIGHT": await input.RightAsync(); break;
                                case "UP": await input.UpAsync(); break;
                                case "DOWN": await input.DownAsync(); break;
                                case "ENTER":
                                case "OK": await input.OkAsync(); break;
                                case "HOME": await input.HomeAsync(); break;
                                case "BACK": await input.BackAsync(); break;
                                case "MENU": await input.MenuAsync(); break;
                                case "PLAY": await input.PlayAsync(); break;
                                case "PAUSE": await input.PauseAsync(); break;
                                case "STOP": await input.StopAsync(); break;
                                case "MUTE": await input.MuteAsync(); break;
                                case "VOLUMEUP": await input.VolumeUpAsync(); break;
                                case "VOLUMEDOWN": await input.VolumeDownAsync(); break;
                                case "CHANNELUP": await input.ChannelUpAsync(); break;
                                case "CHANNELDOWN": await input.ChannelDownAsync(); break;
                                default:
                                    Console.WriteLine($"Bouton inconnu: {btn}. Valeurs acceptées: LEFT, RIGHT, UP, DOWN, OK, HOME, BACK, MENU, PLAY, PAUSE, STOP, MUTE, VOLUMEUP, VOLUMEDOWN, CHANNELUP, CHANNELDOWN.");
                                    break;
                            }
                        }
                        finally
                        {
                            await input.DisconnectInputAsync();
                        }
                        break;
                }

                Console.WriteLine("Commande exécutée avec succès.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Erreur lors de l'exécution de la commande: {ex.Message}");
            }
            finally
            {
                await client.CloseAsync();
            }
        }

        static Dictionary<string, string> LoadStore(string path)
        {
            if (File.Exists(path))
            {
                try
                {
                    var text = File.ReadAllText(path);
                    return JsonSerializer.Deserialize<Dictionary<string, string>>(text) ?? new Dictionary<string, string>();
                }
                catch
                {
                    // return empty on error
                }
            }
            return new Dictionary<string, string>();
        }

        static void SaveStore(string path, Dictionary<string, string> store)
        {
            try
            {
                var options = new JsonSerializerOptions { WriteIndented = true };
                var text = JsonSerializer.Serialize(store, options);
                File.WriteAllText(path, text);
            }
            catch
            {
                Console.WriteLine($"Impossible d'enregistrer le store dans {path}");
            }
        }
    }
}
