using WebOsTv;

namespace WebOsTv.Web
{
    /// <summary>
    /// Garde UNE connexion WebSocket + UNE session d'entrée pointeur ouvertes en permanence,
    /// pour que chaque appui de touche côté PC se traduise en un envoi quasi instantané
    /// vers la TV (pas de reconnexion/réenregistrement à chaque commande).
    /// </summary>
    public class RemoteSession : IAsyncDisposable
    {
        private readonly AppDatabase _db;
        private readonly SemaphoreSlim _lock = new(1, 1);

        private WebOsTvClient? _client;
        private InputControl? _input;
        private MediaControl? _media;
        private SystemControl? _system;
        private ApplicationControl? _apps;
        private volatile bool _keyboardVisible;

        private CancellationTokenSource? _pingCts;

        public event Action<RemoteSession>? StatusChanged;

        public bool IsConnected => _client != null;
        public string? Host { get; private set; }

        // Vrai quand la TV affiche son clavier virtuel (champ de saisie
        // focus côté TV) : c'est à ce moment-là que les lettres tapées côté
        // PC doivent être envoyées comme texte plutôt qu'ignorées.
        public bool KeyboardVisible => _keyboardVisible;

        public RemoteSession(AppDatabase db)
        {
            _db = db;
        }

        public async Task ConnectAsync(string host, bool secure)
        {
            await _lock.WaitAsync();
            try
            {
                await DisconnectInternalAsync();

                // Réutilise la client_key déjà connue pour cette TV (si déjà appairée
                // précédemment) pour éviter de redemander le pairing à chaque fois.
                var store = new Dictionary<string, string>();
                var existingKey = _db.GetClientKey(host);
                if (existingKey != null)
                {
                    store["client_key"] = existingKey;
                }

                var client = new WebOsTvClient(host, secure);
                await client.ConnectAsync();

                await foreach (var status in client.RegisterAsync(store))
                {
                    // L'utilisateur doit accepter la 1ère fois sur la TV ; ensuite
                    // client_key est réutilisée et l'association est instantanée.
                }

                _db.SaveTvProfile(host, secure, store.TryGetValue("client_key", out var key) ? key : existingKey);

                client.Disconnected += () =>
                {
                    // Évite de bloquer le thread de réception WebSocket et gère les locks
                    _ = Task.Run(async () => await DisconnectAsync());
                };

                var input = new InputControl(client);
                await input.ConnectInputAsync();

                _client = client;
                _input = input;
                _media = new MediaControl(client);
                _system = new SystemControl(client);
                _apps = new ApplicationControl(client);
                Host = host;
                _keyboardVisible = false;

                try
                {
                    input.SubscribeKeyboardState(visible =>
                    {
                        if (_keyboardVisible != visible)
                        {
                            _keyboardVisible = visible;
                            StatusChanged?.Invoke(this);
                        }
                    });
                }
                catch
                {
                    // Si la TV/firmware ne supporte pas cette souscription, on continue
                    // sans détection du mode saisie (les lettres restent alors ignorées).
                }

                _pingCts = new CancellationTokenSource();
                _ = StartPingLoopAsync(_client, _pingCts.Token);

                StatusChanged?.Invoke(this);
            }
            finally
            {
                _lock.Release();
            }
        }

        private async Task StartPingLoopAsync(WebOsTvClient client, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                var intervalSec = _db.GetSettingDouble(AppDatabase.SettingPingInterval, 5);
                try { await Task.Delay(TimeSpan.FromSeconds(intervalSec), token); }
                catch (TaskCanceledException) { break; }

                if (token.IsCancellationRequested) break;

                try
                {
                    // Ping applicatif (timeout de 3 secondes)
                    await client.RequestAsync("ssap://api/getServiceList", null, 3);
                }
                catch (Exception)
                {
                    // Timeout ou erreur réseau : la TV est injoignable silencieusement
                    if (!token.IsCancellationRequested)
                    {
                        _ = Task.Run(async () => await DisconnectAsync());
                    }
                    break;
                }
            }
        }

        public async Task DisconnectAsync()
        {
            await _lock.WaitAsync();
            try
            {
                await DisconnectInternalAsync();
            }
            finally
            {
                _lock.Release();
            }
        }

        private async Task DisconnectInternalAsync()
        {
            if (_pingCts != null)
            {
                _pingCts.Cancel();
                _pingCts.Dispose();
                _pingCts = null;
            }

            if (_input != null)
            {
                // Les erreurs de déconnexion sont ignorées intentionnellement : la
                // session peut déjà être morte (TV éteinte, perte réseau). On nettoie
                // les références ci-dessous dans tous les cas.
                try { await _input.DisconnectInputAsync(); }
                catch (Exception) { /* voir commentaire ci-dessus */ }
            }
            if (_client != null)
            {
                try { await _client.CloseAsync(); }
                catch (Exception) { /* voir commentaire ci-dessus */ }
                _client.Dispose();
            }
            _client = null;
            _input = null;
            _media = null;
            _system = null;
            _apps = null;
            Host = null;
            _keyboardVisible = false;

            StatusChanged?.Invoke(this);
        }

        /// <summary>
        /// Tente de se reconnecter automatiquement à la dernière TV utilisée
        /// (lue en base). Comme la client_key est déjà connue de cette TV,
        /// aucune popup d'appairage n'est nécessaire : la reconnexion est
        /// silencieuse si la TV est allumée et joignable sur le réseau.
        /// Appelée au démarrage du serveur, et par le front-end quand une
        /// page constate que la session n'est plus connectée.
        /// </summary>
        public async Task<bool> TryAutoReconnectAsync()
        {
            if (IsConnected) return true;

            var last = _db.GetLastTvProfile();
            if (last == null) return false;

            try
            {
                await ConnectAsync(last.Host, last.Secure);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private const string NotConnectedMessage = "Non connecté à une TV.";

        private InputControl RequireInput() => _input ?? throw new InvalidOperationException(NotConnectedMessage);
        private MediaControl RequireMedia() => _media ?? throw new InvalidOperationException(NotConnectedMessage);
        private SystemControl RequireSystem() => _system ?? throw new InvalidOperationException(NotConnectedMessage);
        private ApplicationControl RequireApps() => _apps ?? throw new InvalidOperationException(NotConnectedMessage);

        public Task SendButtonAsync(string name)
        {
            var input = RequireInput();
            return (name.ToUpperInvariant()) switch
            {
                "LEFT" => input.LeftAsync(),
                "RIGHT" => input.RightAsync(),
                "UP" => input.UpAsync(),
                "DOWN" => input.DownAsync(),
                "OK" or "ENTER" => input.OkAsync(),
                "HOME" => input.HomeAsync(),
                "BACK" => input.BackAsync(),
                "MENU" => input.MenuAsync(),
                "PLAY" => input.PlayAsync(),
                "PAUSE" => input.PauseAsync(),
                "STOP" => input.StopAsync(),
                "REWIND" => input.RewindAsync(),
                "FASTFORWARD" => input.FastForwardAsync(),
                "MUTE" => input.MuteAsync(),
                "VOLUMEUP" => input.VolumeUpAsync(),
                "VOLUMEDOWN" => input.VolumeDownAsync(),
                "CHANNELUP" => input.ChannelUpAsync(),
                "CHANNELDOWN" => input.ChannelDownAsync(),
                "RED" => input.RedAsync(),
                "GREEN" => input.GreenAsync(),
                "YELLOW" => input.YellowAsync(),
                "BLUE" => input.BlueAsync(),
                "INFO" => input.InfoAsync(),
                "EXIT" => input.ExitAsync(),
                "CC" => input.CcAsync(),
                "0" => input.Num0Async(),
                "1" => input.Num1Async(),
                "2" => input.Num2Async(),
                "3" => input.Num3Async(),
                "4" => input.Num4Async(),
                "5" => input.Num5Async(),
                "6" => input.Num6Async(),
                "7" => input.Num7Async(),
                "8" => input.Num8Async(),
                "9" => input.Num9Async(),
                _ => input.SendButtonAsync(name.ToUpperInvariant())
            };
        }

        // Envoie du texte au champ de saisie actuellement focus sur la TV
        // (lettres, espace, ou contenu du presse-papier collé via Ctrl+V).
        public Task TypeAsync(string text) => RequireInput().TypeAsync(text);
        public Task DeleteAsync(int count = 1) => RequireInput().DeleteAsync(count);

        public Task MouseMoveAsync(int dx, int dy, int drag = 0) => RequireInput().MoveAsync(dx, dy, drag);
        public Task MouseClickAsync() => RequireInput().ClickAsync();
        public Task MouseScrollAsync(int dx, int dy) => RequireInput().ScrollAsync(dx, dy);

        public Task SetVolumeAsync(int volume) => RequireMedia().SetVolumeAsync(volume);
        public Task MuteAsync(bool mute) => RequireMedia().MuteAsync(mute);
        public Task NotifyAsync(string message) => RequireSystem().NotifyAsync(message);
        public Task PowerOffAsync() => RequireSystem().PowerOffAsync();
        public Task<List<Application>> ListAppsAsync() => RequireApps().ListAppsAsync();
        public Task<List<Application>> ListLaunchPointsAsync() => RequireApps().ListLaunchPointsAsync();

        public Task LaunchAsync(string appId)
        {
            var app = new Application(new Dictionary<string, object> { ["id"] = appId });
            return RequireApps().LaunchAsync(app);
        }

        public async ValueTask DisposeAsync()
        {
            await DisconnectAsync();
        }
    }
}
