using System;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace WebOsTv
{
    public class WebOsTvControlBase
    {
        protected readonly WebOsTvClient Client;
        private readonly Dictionary<string, string> _subscriptions = new();

        public WebOsTvControlBase(WebOsTvClient client)
        {
            Client = client;
        }

        protected async Task<JsonElement> ExecCommandAsync(
            string uri,
            object? payload,
            bool block = true,
            int timeoutSeconds = 60,
            Action<bool, JsonElement>? callback = null,
            Func<JsonElement, JsonElement>? returnFn = null)
        {
            returnFn ??= (x => x);

            if (callback != null)
            {
                Client.SendMessage("request", uri, payload, callback: doc =>
                {
                    var root = doc.RootElement;
                    var payloadEl = root.TryGetProperty("payload", out var p) ? p : default;
                    if (root.TryGetProperty("type", out var typeProp) && typeProp.GetString() == "error")
                    {
                        var error = root.TryGetProperty("error", out var errProp) ? errProp.GetString() : "Unknown Communication Error";
                        callback(false, JsonDocument.Parse(JsonSerializer.Serialize(new { errorText = error })).RootElement);
                        return;
                    }

                    try
                    {
                        ValidateResponse(doc);
                        callback(true, returnFn(payloadEl));
                    }
                    catch (Exception ex)
                    {
                        callback(false, JsonDocument.Parse(JsonSerializer.Serialize(new { errorText = ex.Message })).RootElement);
                    }
                });
                return default;
            }

            if (block)
            {
                var doc = await Client.RequestAsync(uri, payload, timeoutSeconds);
                ValidateResponse(doc);
                var root = doc.RootElement;
                var payloadEl = root.TryGetProperty("payload", out var p) ? p : default;
                return returnFn(payloadEl);
            }
            else
            {
                Client.SendMessage("request", uri, payload);
                return default;
            }
        }

        protected void ValidateResponse(JsonDocument doc, string key = "returnValue")
        {
            var root = doc.RootElement;
            if (root.TryGetProperty("type", out var typeProp) && typeProp.GetString() == "error")
            {
                var error = root.TryGetProperty("error", out var errProp) ? errProp.GetString() : "Unknown Communication Error";
                throw new IOException(error);
            }

            if (root.TryGetProperty("payload", out var payload))
            {
                if (payload.TryGetProperty(key, out var retVal))
                {
                    if (retVal.ValueKind == JsonValueKind.True)
                        return;
                    if (retVal.ValueKind == JsonValueKind.False)
                    {
                        var errorText = payload.TryGetProperty("errorText", out var errTextProp) ? errTextProp.GetString() : "Unknown error.";
                        throw new IOException(errorText);
                    }
                }
            }
        }

        protected void ValidateSubscriptionResponse(JsonElement payload)
        {
            bool hasValidReturn = payload.TryGetProperty("returnValue", out var retVal) && retVal.ValueKind == JsonValueKind.True;
            bool hasValidSubscribed = payload.TryGetProperty("subscribed", out var subVal) && subVal.ValueKind == JsonValueKind.True;
            if (hasValidReturn || hasValidSubscribed)
            {
                return;
            }

            var errorText = payload.TryGetProperty("errorText", out var errTextProp) ? errTextProp.GetString() : "Unknown subscription error.";
            throw new IOException(errorText);
        }

        protected void SubscribeCommand(
            string name,
            string uri,
            Action<bool, JsonElement> callback,
            object? payload = null,
            Func<JsonElement, JsonElement>? returnFn = null,
            bool validateSubscription = true)
        {
            returnFn ??= (x => x);

            if (_subscriptions.ContainsKey(name))
            {
                throw new ArgumentException("Already subscribed.");
            }

            var uid = Guid.NewGuid().ToString();
            _subscriptions[name] = uid;

            Client.Subscribe(uri, uid, payloadVal =>
            {
                if (validateSubscription)
                {
                    try
                    {
                        ValidateSubscriptionResponse(payloadVal);
                        callback(true, returnFn(payloadVal));
                    }
                    catch (Exception ex)
                    {
                        callback(false, JsonDocument.Parse(JsonSerializer.Serialize(new { errorText = ex.Message })).RootElement);
                    }
                }
                else
                {
                    callback(true, returnFn(payloadVal));
                }
            }, payload);
        }

        protected void UnsubscribeCommand(string name)
        {
            if (!_subscriptions.Remove(name, out var uid))
            {
                throw new ArgumentException("Not subscribed.");
            }
            Client.Unsubscribe(uid);
        }
    }

    public class MediaControl : WebOsTvControlBase
    {
        public MediaControl(WebOsTvClient client) : base(client) { }

        public List<AudioOutputSource> ListAudioOutputSources()
        {
            var sources = new[] { "tv_speaker", "external_speaker", "soundbar", "bt_soundbar", "tv_external_speaker" };
            var list = new List<AudioOutputSource>();
            foreach (var s in sources)
            {
                list.Add(new AudioOutputSource(s));
            }
            return list;
        }

        public Task VolumeUpAsync(bool block = true, Action<bool, JsonElement>? callback = null)
            => ExecCommandAsync("ssap://audio/volumeUp", null, block: block, callback: callback);

        public Task VolumeDownAsync(bool block = true, Action<bool, JsonElement>? callback = null)
            => ExecCommandAsync("ssap://audio/volumeDown", null, block: block, callback: callback);

        public async Task<JsonElement> GetVolumeAsync(bool block = true, Action<bool, JsonElement>? callback = null)
            => await ExecCommandAsync("ssap://audio/getVolume", null, block: block, callback: callback);

        public Task SetVolumeAsync(int volume, bool block = true, Action<bool, JsonElement>? callback = null)
            => ExecCommandAsync("ssap://audio/setVolume", new { volume }, block: block, callback: callback);

        public Task MuteAsync(bool mute, bool block = true, Action<bool, JsonElement>? callback = null)
            => ExecCommandAsync("ssap://audio/setMute", new { mute }, block: block, callback: callback);

        public Task PlayAsync(bool block = true, Action<bool, JsonElement>? callback = null)
            => ExecCommandAsync("ssap://media.controls/play", null, block: block, callback: callback);

        public Task PauseAsync(bool block = true, Action<bool, JsonElement>? callback = null)
            => ExecCommandAsync("ssap://media.controls/pause", null, block: block, callback: callback);

        public Task StopAsync(bool block = true, Action<bool, JsonElement>? callback = null)
            => ExecCommandAsync("ssap://media.controls/stop", null, block: block, callback: callback);

        public Task RewindAsync(bool block = true, Action<bool, JsonElement>? callback = null)
            => ExecCommandAsync("ssap://media.controls/rewind", null, block: block, callback: callback);

        public Task FastForwardAsync(bool block = true, Action<bool, JsonElement>? callback = null)
            => ExecCommandAsync("ssap://media.controls/fastForward", null, block: block, callback: callback);

        public async Task<AudioOutputSource> GetAudioOutputAsync(bool block = true, Action<bool, AudioOutputSource>? callback = null)
        {
            Func<JsonElement, JsonElement> returnFn = p => p;
            Action<bool, JsonElement>? wrapperCallback = null;
            if (callback != null)
            {
                wrapperCallback = (status, el) =>
                {
                    if (status)
                    {
                        var soundOutput = el.TryGetProperty("soundOutput", out var prop) ? prop.GetString() ?? string.Empty : string.Empty;
                        callback(true, new AudioOutputSource(soundOutput));
                    }
                    else
                    {
                        callback(false, null!);
                    }
                };
            }

            var res = await ExecCommandAsync("ssap://audio/getSoundOutput", null, block: block, callback: wrapperCallback, returnFn: returnFn);
            if (block && callback == null)
            {
                var soundOutput = res.TryGetProperty("soundOutput", out var prop) ? prop.GetString() ?? string.Empty : string.Empty;
                return new AudioOutputSource(soundOutput);
            }
            return null!;
        }

        public Task SetAudioOutputAsync(AudioOutputSource source, bool block = true, Action<bool, JsonElement>? callback = null)
            => ExecCommandAsync("ssap://audio/changeSoundOutput", new { output = source.Data }, block: block, callback: callback);

        public void SubscribeVolume(Action<bool, JsonElement> callback)
            => SubscribeCommand("volume", "ssap://audio/getVolume", callback);

        public void UnsubscribeVolume()
            => UnsubscribeCommand("volume");

        public void SubscribeAudioOutput(Action<bool, AudioOutputSource> callback)
        {
            SubscribeCommand("audioOutput", "ssap://audio/getSoundOutput", (status, el) =>
            {
                if (status)
                {
                    var soundOutput = el.TryGetProperty("soundOutput", out var prop) ? prop.GetString() ?? string.Empty : string.Empty;
                    callback(true, new AudioOutputSource(soundOutput));
                }
                else
                {
                    callback(false, null!);
                }
            });
        }

        public void UnsubscribeAudioOutput()
            => UnsubscribeCommand("audioOutput");
    }

    public class TvControl : WebOsTvControlBase
    {
        public TvControl(WebOsTvClient client) : base(client) { }

        public Task ChannelDownAsync(bool block = true, Action<bool, JsonElement>? callback = null)
            => ExecCommandAsync("ssap://tv/channelDown", null, block: block, callback: callback);

        public Task ChannelUpAsync(bool block = true, Action<bool, JsonElement>? callback = null)
            => ExecCommandAsync("ssap://tv/channelUp", null, block: block, callback: callback);

        public Task SetChannelWithIdAsync(string channelId, bool block = true, Action<bool, JsonElement>? callback = null)
            => ExecCommandAsync("ssap://tv/openChannel", new { channelId }, block: block, callback: callback);

        public Task<JsonElement> GetCurrentChannelAsync(bool block = true, Action<bool, JsonElement>? callback = null)
            => ExecCommandAsync("ssap://tv/getCurrentChannel", null, block: block, callback: callback);

        public Task<JsonElement> GetChannelListAsync(bool block = true, Action<bool, JsonElement>? callback = null)
            => ExecCommandAsync("ssap://tv/getChannelList", null, block: block, callback: callback);

        public Task<JsonElement> GetCurrentProgramAsync(bool block = true, Action<bool, JsonElement>? callback = null)
            => ExecCommandAsync("ssap://tv/getChannelProgramInfo", null, block: block, callback: callback);

        public void SubscribeCurrentChannel(Action<bool, JsonElement> callback)
            => SubscribeCommand("currentChannel", "ssap://tv/getCurrentChannel", callback);

        public void UnsubscribeCurrentChannel()
            => UnsubscribeCommand("currentChannel");
    }

    public class SystemControl : WebOsTvControlBase
    {
        public SystemControl(WebOsTvClient client) : base(client) { }

        public Task PowerOffAsync(bool block = true, Action<bool, JsonElement>? callback = null)
            => ExecCommandAsync("ssap://system/turnOff", null, block: block, callback: callback);

        public Task ScreenOffAsync(bool block = true, Action<bool, JsonElement>? callback = null)
            => ExecCommandAsync("ssap://com.webos.service.tvpower/power/turnOffScreen", new { standbyMode = "active" }, block: block, callback: callback);

        public Task ScreenOnAsync(bool block = true, Action<bool, JsonElement>? callback = null)
            => ExecCommandAsync("ssap://com.webos.service.tvpower/power/turnOnScreen", new { standbyMode = "active" }, block: block, callback: callback);

        public Task<JsonElement> InfoAsync(bool block = true, Action<bool, JsonElement>? callback = null)
            => ExecCommandAsync("ssap://com.webos.service.update/getCurrentSWInformation", null, block: block, callback: callback);

        public Task NotifyAsync(string message, byte[]? iconBytes = null, string? iconExt = null, bool block = true, Action<bool, JsonElement>? callback = null)
        {
            var payload = new Dictionary<string, object?>
            {
                ["message"] = message,
                ["iconData"] = iconBytes != null ? Convert.ToBase64String(iconBytes) : null,
                ["iconExtension"] = iconExt
            };
            return ExecCommandAsync("ssap://system.notifications/createToast", payload, block: block, callback: callback);
        }
    }

    public class ApplicationControl : WebOsTvControlBase
    {
        public ApplicationControl(WebOsTvClient client) : base(client) { }

        public async Task<List<Application>> ListAppsAsync(bool block = true, Action<bool, List<Application>>? callback = null)
        {
            Func<JsonElement, JsonElement> returnFn = p => p;
            Action<bool, JsonElement>? wrapperCallback = null;
            if (callback != null)
            {
                wrapperCallback = (status, el) =>
                {
                    if (status)
                    {
                        var list = ParseApplications(el, "apps");
                        callback(true, list);
                    }
                    else
                    {
                        callback(false, null!);
                    }
                };
            }

            var res = await ExecCommandAsync("ssap://com.webos.applicationManager/listApps", null, block: block, callback: wrapperCallback, returnFn: returnFn);
            if (block && callback == null)
            {
                return ParseApplications(res, "apps");
            }
            return null!;
        }

        // Contrairement à listApps (catalogue brut de toutes les apps installées,
        // pas forcément dans un ordre utile), listLaunchPoints reflète les
        // raccourcis tels qu'affichés sur l'écran d'accueil de la TV, dans le
        // même ordre (y compris après un réarrangement manuel par l'utilisateur
        // depuis la télécommande LG). C'est ce qu'utilisent la plupart des
        // implémentations tierces (pylgtv, bscpylgtv, node webos-client, etc.)
        // pour reproduire fidèlement le launcher.
        public async Task<List<Application>> ListLaunchPointsAsync(bool block = true, Action<bool, List<Application>>? callback = null)
        {
            Func<JsonElement, JsonElement> returnFn = p => p;
            Action<bool, JsonElement>? wrapperCallback = null;
            if (callback != null)
            {
                wrapperCallback = (status, el) =>
                {
                    if (status)
                    {
                        var list = ParseApplications(el, "launchPoints");
                        callback(true, list);
                    }
                    else
                    {
                        callback(false, null!);
                    }
                };
            }

            var res = await ExecCommandAsync("ssap://com.webos.applicationManager/listLaunchPoints", null, block: block, callback: wrapperCallback, returnFn: returnFn);
            if (block && callback == null)
            {
                return ParseApplications(res, "launchPoints");
            }
            return null!;
        }

        private List<Application> ParseApplications(JsonElement rootPayload, string arrayProperty)
        {
            var list = new List<Application>();
            if (rootPayload.TryGetProperty(arrayProperty, out var appsProp) && appsProp.ValueKind == JsonValueKind.Array)
            {
                foreach (var appEl in appsProp.EnumerateArray())
                {
                    var data = JsonSerializer.Deserialize<Dictionary<string, object>>(appEl.GetRawText());
                    if (data != null)
                    {
                        list.Add(new Application(data));
                    }
                }
            }
            return list;
        }

        public Task LaunchAsync(Application app, string? contentId = null, Dictionary<string, object>? parameters = null, bool block = true, Action<bool, JsonElement>? callback = null)
        {
            var payload = new Dictionary<string, object?>
            {
                ["id"] = app.Id,
                ["contentId"] = contentId,
                ["params"] = parameters
            };
            return ExecCommandAsync("ssap://system.launcher/launch", payload, block: block, callback: callback);
        }

        public async Task<string> GetCurrentAsync(bool block = true, Action<bool, string>? callback = null)
        {
            Func<JsonElement, JsonElement> returnFn = p => p;
            Action<bool, JsonElement>? wrapperCallback = null;
            if (callback != null)
            {
                wrapperCallback = (status, el) =>
                {
                    if (status)
                    {
                        var appId = el.TryGetProperty("appId", out var prop) ? prop.GetString() ?? string.Empty : string.Empty;
                        callback(true, appId);
                    }
                    else
                    {
                        callback(false, null!);
                    }
                };
            }

            var res = await ExecCommandAsync("ssap://com.webos.applicationManager/getForegroundAppInfo", null, block: block, callback: wrapperCallback, returnFn: returnFn);
            if (block && callback == null)
            {
                return res.TryGetProperty("appId", out var prop) ? prop.GetString() ?? string.Empty : string.Empty;
            }
            return null!;
        }

        public Task CloseAsync(Dictionary<string, object> parameters, bool block = true, Action<bool, JsonElement>? callback = null)
            => ExecCommandAsync("ssap://system.launcher/close", parameters, block: block, callback: callback);

        public void SubscribeCurrent(Action<bool, string> callback)
        {
            SubscribeCommand("currentApp", "ssap://com.webos.applicationManager/getForegroundAppInfo", (status, el) =>
            {
                if (status)
                {
                    var appId = el.TryGetProperty("appId", out var prop) ? prop.GetString() ?? string.Empty : string.Empty;
                    callback(true, appId);
                }
                else
                {
                    callback(false, null!);
                }
            });
        }

        public void UnsubscribeCurrent()
            => UnsubscribeCommand("currentApp");
    }

    public class SourceControl : WebOsTvControlBase
    {
        public SourceControl(WebOsTvClient client) : base(client) { }

        public async Task<List<InputSource>> ListSourcesAsync(bool block = true, Action<bool, List<InputSource>>? callback = null)
        {
            Func<JsonElement, JsonElement> returnFn = p => p;
            Action<bool, JsonElement>? wrapperCallback = null;
            if (callback != null)
            {
                wrapperCallback = (status, el) =>
                {
                    if (status)
                    {
                        var list = ParseSources(el);
                        callback(true, list);
                    }
                    else
                    {
                        callback(false, null!);
                    }
                };
            }

            var res = await ExecCommandAsync("ssap://tv/getExternalInputList", null, block: block, callback: wrapperCallback, returnFn: returnFn);
            if (block && callback == null)
            {
                return ParseSources(res);
            }
            return null!;
        }

        private List<InputSource> ParseSources(JsonElement rootPayload)
        {
            var list = new List<InputSource>();
            if (rootPayload.TryGetProperty("devices", out var devicesProp) && devicesProp.ValueKind == JsonValueKind.Array)
            {
                foreach (var devEl in devicesProp.EnumerateArray())
                {
                    var data = JsonSerializer.Deserialize<Dictionary<string, object>>(devEl.GetRawText());
                    if (data != null)
                    {
                        list.Add(new InputSource(data));
                    }
                }
            }
            return list;
        }

        public Task SetSourceAsync(InputSource source, bool block = true, Action<bool, JsonElement>? callback = null)
        {
            var payload = new Dictionary<string, object>
            {
                ["inputId"] = source.Id
            };
            return ExecCommandAsync("ssap://tv/switchInput", payload, block: block, callback: callback);
        }
    }

    public class InputControl : WebOsTvControlBase
    {
        private IWebSocket? _mouseWs;
        private SemaphoreSlim? _mouseSendLock;
        private readonly Func<IWebSocket>? _mouseWsFactory;

        public InputControl(WebOsTvClient client, Func<IWebSocket>? mouseWsFactory = null) : base(client)
        {
            _mouseWsFactory = mouseWsFactory;
        }

        public async Task ConnectInputAsync(CancellationToken cancellationToken = default)
        {
            var res = await Client.RequestAsync("ssap://com.webos.service.networkinput/getPointerInputSocket", null);
            ValidateResponse(res);
            var root = res.RootElement;
            if (root.TryGetProperty("payload", out var payload) &&
                payload.TryGetProperty("socketPath", out var socketPathProp))
            {
                var socketPath = socketPathProp.GetString();
                if (string.IsNullOrEmpty(socketPath))
                {
                    throw new IOException("Unable to connect to mouse.");
                }

                if (_mouseWsFactory != null)
                {
                    _mouseWs = _mouseWsFactory();
                }
                else
                {
                    // La TV renvoie souvent un socketPath en wss:// avec un certificat
                    // auto-signé (nom ne correspondant pas à l'IP), même quand la
                    // connexion principale est en ws:// non sécurisé. On applique donc
                    // ici le même bypass de validation que WebOsTvClient, pour éviter
                    // un RemoteCertificateNameMismatch sur cette socket secondaire.
                    var mouseClientWs = new ClientWebSocket();
                    mouseClientWs.Options.RemoteCertificateValidationCallback = (sender, cert, chain, sslPolicyErrors) => true;
                    _mouseWs = new SystemWebSocket(mouseClientWs);
                }

                _mouseSendLock = new SemaphoreSlim(1, 1);
                await _mouseWs.ConnectAsync(new Uri(socketPath), cancellationToken);
            }
            else
            {
                throw new IOException("Unable to connect to mouse.");
            }
        }

        public async Task DisconnectInputAsync(CancellationToken cancellationToken = default)
        {
            if (_mouseWs != null)
            {
                if (_mouseWs.State == WebSocketState.Open || _mouseWs.State == WebSocketState.CloseReceived || _mouseWs.State == WebSocketState.CloseSent)
                {
                    try
                    {
                        await _mouseWs.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closing", cancellationToken);
                    }
                    catch { }
                }
                _mouseWs.Dispose();
                _mouseWs = null;
            }
            _mouseSendLock?.Dispose();
            _mouseSendLock = null;
        }

        public Task TypeAsync(string text, bool block = true, Action<bool, JsonElement>? callback = null)
        {
            var payload = new { text, replace = 0 };
            return ExecCommandAsync("ssap://com.webos.service.ime/insertText", payload, block: block, callback: callback);
        }

        public Task DeleteAsync(int count, bool block = true, Action<bool, JsonElement>? callback = null)
        {
            var payload = new { count };
            return ExecCommandAsync("ssap://com.webos.service.ime/deleteCharacters", payload, block: block, callback: callback);
        }

        public Task EnterAsync(bool block = true, Action<bool, JsonElement>? callback = null)
            => ExecCommandAsync("ssap://com.webos.service.ime/sendEnterKey", null, block: block, callback: callback);

        /// <summary>
        /// S'abonne à l'état du clavier virtuel affiché par la TV (ouvert dès
        /// qu'un champ de saisie a le focus côté TV, fermé sinon). Permet au
        /// serveur de savoir si les lettres tapées côté PC doivent être
        /// envoyées comme texte (ssap://.../insertText) ou ignorées.
        /// Best-effort : selon le firmware, le champ booléen exact varie, on
        /// couvre donc plusieurs noms connus plutôt qu'un seul.
        /// </summary>
        public void SubscribeKeyboardState(Action<bool> onChange)
        {
            SubscribeCommand(
                "keyboard-state",
                "ssap://com.webos.service.ime/registerRemoteKeyboard",
                (ok, payload) =>
                {
                    if (!ok) return;
                    onChange(ParseKeyboardVisible(payload));
                },
                validateSubscription: false);
        }

        private static bool ParseKeyboardVisible(JsonElement payload)
        {
            if (payload.ValueKind != JsonValueKind.Object) return false;

            // Forme réellement observée sur des TV webOS (cf. traces SSAP publiques) :
            // {"currentWidget":{"focus":true,"contentType":"text",...},"focusChanged":true}
            // Le champ disparaît quand le clavier se ferme.
            if (payload.TryGetProperty("currentWidget", out var widget) && widget.ValueKind == JsonValueKind.Object)
            {
                if (widget.TryGetProperty("focus", out var wf) && (wf.ValueKind == JsonValueKind.True || wf.ValueKind == JsonValueKind.False))
                    return wf.GetBoolean();

                // currentWidget présent mais sans champ "focus" explicite : un
                // widget de saisie est bien décrit, on considère le clavier ouvert.
                return true;
            }

            // Variantes de secours vues dans d'autres implémentations/firmwares.
            if (payload.TryGetProperty("isVisible", out var v1) && (v1.ValueKind == JsonValueKind.True || v1.ValueKind == JsonValueKind.False))
                return v1.GetBoolean();

            if (payload.TryGetProperty("focus", out var v2) && (v2.ValueKind == JsonValueKind.True || v2.ValueKind == JsonValueKind.False))
                return v2.GetBoolean();

            if (payload.TryGetProperty("visibility", out var v3) && v3.ValueKind == JsonValueKind.String)
            {
                var s = v3.GetString();
                return string.Equals(s, "on", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(s, "open", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(s, "true", StringComparison.OrdinalIgnoreCase);
            }

            // Pas de currentWidget dans la réponse : le clavier n'est pas affiché.
            return false;
        }

        private async Task SendMouseCommandAsync(string commandPayload)
        {
            if (_mouseWs == null || _mouseWs.State != WebSocketState.Open || _mouseSendLock == null)
            {
                throw new IOException("Mouse input is not connected.");
            }

            var bytes = Encoding.UTF8.GetBytes(commandPayload);
            await _mouseSendLock.WaitAsync();
            try
            {
                await _mouseWs.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None);
            }
            finally
            {
                _mouseSendLock.Release();
            }
        }

        public async Task MoveAsync(int dx, int dy, int drag = 0)
        {
            var sb = new StringBuilder();
            sb.Append("type:move\n");
            sb.Append($"dx:{dx}\n");
            sb.Append($"dy:{dy}\n");
            sb.Append($"down:{drag}\n\n");
            await SendMouseCommandAsync(sb.ToString());
        }

        public async Task ClickAsync()
        {
            await SendMouseCommandAsync("type:click\n\n");
        }

        public async Task ScrollAsync(int dx, int dy)
        {
            var sb = new StringBuilder();
            sb.Append("type:scroll\n");
            sb.Append($"dx:{dx}\n");
            sb.Append($"dy:{dy}\n\n");
            await SendMouseCommandAsync(sb.ToString());
        }

        public async Task LeftAsync() => await SendButtonAsync("LEFT");
        public async Task RightAsync() => await SendButtonAsync("RIGHT");
        public async Task DownAsync() => await SendButtonAsync("DOWN");
        public async Task UpAsync() => await SendButtonAsync("UP");
        public async Task HomeAsync() => await SendButtonAsync("HOME");
        public async Task BackAsync() => await SendButtonAsync("BACK");
        public async Task MenuAsync() => await SendButtonAsync("MENU");
        public async Task OkAsync() => await SendButtonAsync("ENTER");
        public async Task DashAsync() => await SendButtonAsync("DASH");
        public async Task InfoAsync() => await SendButtonAsync("INFO");

        public async Task Num1Async() => await SendButtonAsync("1");
        public async Task Num2Async() => await SendButtonAsync("2");
        public async Task Num3Async() => await SendButtonAsync("3");
        public async Task Num4Async() => await SendButtonAsync("4");
        public async Task Num5Async() => await SendButtonAsync("5");
        public async Task Num6Async() => await SendButtonAsync("6");
        public async Task Num7Async() => await SendButtonAsync("7");
        public async Task Num8Async() => await SendButtonAsync("8");
        public async Task Num9Async() => await SendButtonAsync("9");
        public async Task Num0Async() => await SendButtonAsync("0");

        public async Task AsteriskAsync() => await SendButtonAsync("ASTERISK");
        public async Task CcAsync() => await SendButtonAsync("CC");
        public async Task ExitAsync() => await SendButtonAsync("EXIT");
        public async Task MuteAsync() => await SendButtonAsync("MUTE");
        public async Task RedAsync() => await SendButtonAsync("RED");
        public async Task GreenAsync() => await SendButtonAsync("GREEN");
        public async Task YellowAsync() => await SendButtonAsync("YELLOW");
        public async Task BlueAsync() => await SendButtonAsync("BLUE");
        public async Task VolumeUpAsync() => await SendButtonAsync("VOLUMEUP");
        public async Task VolumeDownAsync() => await SendButtonAsync("VOLUMEDOWN");
        public async Task ChannelUpAsync() => await SendButtonAsync("CHANNELUP");
        public async Task ChannelDownAsync() => await SendButtonAsync("CHANNELDOWN");
        public async Task PlayAsync() => await SendButtonAsync("PLAY");
        public async Task PauseAsync() => await SendButtonAsync("PAUSE");
        public async Task StopAsync() => await SendButtonAsync("STOP");
        public async Task RewindAsync() => await SendButtonAsync("REWIND");
        public async Task FastForwardAsync() => await SendButtonAsync("FASTFORWARD");

        public async Task SendButtonAsync(string name)
        {
            await SendMouseCommandAsync($"type:button\nname:{name}\n\n");
        }
    }
}
