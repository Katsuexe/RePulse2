using System.Text.Json;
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
        private readonly string _storePath;
        private readonly SemaphoreSlim _lock = new(1, 1);

        private WebOsTvClient? _client;
        private InputControl? _input;
        private MediaControl? _media;
        private SystemControl? _system;
        private ApplicationControl? _apps;

        public bool IsConnected => _client != null;
        public string? Host { get; private set; }

        public RemoteSession(string storePath)
        {
            _storePath = storePath;
        }

        public async Task ConnectAsync(string host, bool secure)
        {
            await _lock.WaitAsync();
            try
            {
                await DisconnectInternalAsync();

                var store = LoadStore();
                var client = new WebOsTvClient(host, secure);
                await client.ConnectAsync();

                await foreach (var status in client.RegisterAsync(store))
                {
                    // L'utilisateur doit accepter la 1ère fois sur la TV ; ensuite
                    // client_key est réutilisée et l'association est instantanée.
                }

                SaveStore(store);

                var input = new InputControl(client);
                await input.ConnectInputAsync();

                _client = client;
                _input = input;
                _media = new MediaControl(client);
                _system = new SystemControl(client);
                _apps = new ApplicationControl(client);
                Host = host;
            }
            finally
            {
                _lock.Release();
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
            if (_input != null)
            {
                try { await _input.DisconnectInputAsync(); } catch { }
            }
            if (_client != null)
            {
                try { await _client.CloseAsync(); } catch { }
                _client.Dispose();
            }
            _client = null;
            _input = null;
            _media = null;
            _system = null;
            _apps = null;
            Host = null;
        }

        private InputControl RequireInput() => _input ?? throw new InvalidOperationException("Non connecté à une TV.");
        private MediaControl RequireMedia() => _media ?? throw new InvalidOperationException("Non connecté à une TV.");
        private SystemControl RequireSystem() => _system ?? throw new InvalidOperationException("Non connecté à une TV.");
        private ApplicationControl RequireApps() => _apps ?? throw new InvalidOperationException("Non connecté à une TV.");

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
                _ => throw new ArgumentException($"Bouton inconnu: {name}")
            };
        }

        public Task MouseMoveAsync(int dx, int dy, int drag = 0) => RequireInput().MoveAsync(dx, dy, drag);
        public Task MouseClickAsync() => RequireInput().ClickAsync();
        public Task MouseScrollAsync(int dx, int dy) => RequireInput().ScrollAsync(dx, dy);

        public Task SetVolumeAsync(int volume) => RequireMedia().SetVolumeAsync(volume);
        public Task MuteAsync(bool mute) => RequireMedia().MuteAsync(mute);
        public Task NotifyAsync(string message) => RequireSystem().NotifyAsync(message);
        public Task PowerOffAsync() => RequireSystem().PowerOffAsync();
        public Task<List<Application>> ListAppsAsync() => RequireApps().ListAppsAsync();

        public Task LaunchAsync(string appId)
        {
            var app = new Application(new Dictionary<string, object> { ["id"] = appId });
            return RequireApps().LaunchAsync(app);
        }

        private Dictionary<string, string> LoadStore()
        {
            if (File.Exists(_storePath))
            {
                try
                {
                    var text = File.ReadAllText(_storePath);
                    return JsonSerializer.Deserialize<Dictionary<string, string>>(text) ?? new Dictionary<string, string>();
                }
                catch { }
            }
            return new Dictionary<string, string>();
        }

        private void SaveStore(Dictionary<string, string> store)
        {
            try
            {
                var options = new JsonSerializerOptions { WriteIndented = true };
                File.WriteAllText(_storePath, JsonSerializer.Serialize(store, options));
            }
            catch { }
        }

        public async ValueTask DisposeAsync()
        {
            await DisconnectAsync();
        }
    }
}
