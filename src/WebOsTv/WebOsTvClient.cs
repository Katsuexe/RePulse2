using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace WebOsTv
{
    public enum RegistrationStatus
    {
        Prompted = 1,
        Registered = 2
    }

    public class WebOsTvClient : IDisposable
    {
        public string Url { get; }
        private readonly IWebSocket _ws;
        private readonly ConcurrentDictionary<string, Waiter> _waiters = new();
        private readonly ConcurrentDictionary<string, string> _subscribers = new();
        private readonly SemaphoreSlim _sendLock = new(1, 1);
        private CancellationTokenSource? _receiveCts;
        private Task? _receiveTask;

        public event Action? Disconnected;

        private class Waiter
        {
            public Action<JsonDocument> Callback { get; }
            public DateTime? CreatedTime { get; }

            public Waiter(Action<JsonDocument> callback, DateTime? createdTime)
            {
                Callback = callback;
                CreatedTime = createdTime;
            }
        }

        private const string Signature = "eyJhbGdvcml0aG0iOiJSU0EtU0hBMjU2Iiwia2V5SWQiOiJ0ZXN0LXNpZ25pbm" +
                                          "ctY2VydCIsInNpZ25hdHVyZVZlcnNpb24iOjF9.hrVRgjCwXVvE2OOSpDZ58hR" +
                                          "+59aFNwYDyjQgKk3auukd7pcegmE2CzPCa0bJ0ZsRAcKkCTJrWo5iDzNhMBWRy" +
                                          "aMOv5zWSrthlf7G128qvIlpMT0YNY+n/FaOHE73uLrS/g7swl3/qH/BGFG2Hu4" +
                                          "RlL48eb3lLKqTt2xKHdCs6Cd4RMfJPYnzgvI4BNrFUKsjkcu+WD4OO2A27Pq1n" +
                                          "50cMchmcaXadJhGrOqH5YmHdOCj5NSHzJYrsW0HPlpuAx/ECMeIZYDh6RMqaFM" +
                                          "2DXzdKX9NmmyqzJ3o/0lkk/N97gfVRLW5hA29yeAwaCViZNCP8iC9aO0q9fQoj" +
                                          "oa7NQnAtw==";

        public WebOsTvClient(string host, bool secure = false, IWebSocket? ws = null)
        {
            Url = secure ? $"wss://{host}:3001/" : $"ws://{host}:3000/";
            if (ws != null)
            {
                _ws = ws;
            }
            else
            {
                var clientWs = new ClientWebSocket();
                clientWs.Options.KeepAliveInterval = TimeSpan.FromSeconds(5);
                if (secure)
                {
                    clientWs.Options.RemoteCertificateValidationCallback = (sender, cert, chain, sslPolicyErrors) => true;
                }
                _ws = new SystemWebSocket(clientWs);
            }
        }

        public async Task ConnectAsync(CancellationToken cancellationToken = default)
        {
            await _ws.ConnectAsync(new Uri(Url), cancellationToken);
            _receiveCts = new CancellationTokenSource();
            _receiveTask = Task.Run(ReceiveLoopAsync, _receiveCts.Token);
        }

        public async Task CloseAsync(CancellationToken cancellationToken = default)
        {
            if (_ws.State == WebSocketState.Open || _ws.State == WebSocketState.CloseReceived || _ws.State == WebSocketState.CloseSent)
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(TimeSpan.FromSeconds(2));
                try
                {
                    await _ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closing", cts.Token);
                }
                catch { }
            }

            if (_receiveCts != null)
            {
                _receiveCts.Cancel();
                if (_receiveTask != null)
                {
                    try { await _receiveTask; } catch { }
                }
            }
        }

        public static List<WebOsTvClient> Discover(bool secure = false)
        {
            var hosts = DiscoveryService.DiscoverAsync(hosts: true).GetAwaiter().GetResult();
            var clients = new List<WebOsTvClient>();
            foreach (var host in hosts)
            {
                clients.Add(new WebOsTvClient(host, secure));
            }
            return clients;
        }

        public async IAsyncEnumerable<RegistrationStatus> RegisterAsync(Dictionary<string, string> store, int timeoutSeconds = 60)
        {
            var payload = GetRegistrationPayload(store.TryGetValue("client_key", out var key) ? key : null);

            var tcsQueue = new BlockingCollection<JsonDocument>();
            var uniqueId = Guid.NewGuid().ToString();

            SendMessage("register", null, payload, uniqueId, callback: doc =>
            {
                tcsQueue.Add(doc);
            }, isSubscription: true);

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));

            try
            {
                while (true)
                {
                    JsonDocument item;
                    try
                    {
                        item = await Task.Run(() => tcsQueue.Take(cts.Token));
                    }
                    catch (OperationCanceledException)
                    {
                        throw new TimeoutException("Timeout registration.");
                    }

                    var root = item.RootElement;
                    if (root.TryGetProperty("payload", out var payloadProp) &&
                        payloadProp.TryGetProperty("pairingType", out var pairingProp) &&
                        pairingProp.GetString() == "PROMPT")
                    {
                        yield return RegistrationStatus.Prompted;
                    }
                    else if (root.TryGetProperty("type", out var typeProp) && typeProp.GetString() == "registered")
                    {
                        if (payloadProp.TryGetProperty("client-key", out var keyProp))
                        {
                            store["client_key"] = keyProp.GetString() ?? string.Empty;
                        }
                        yield return RegistrationStatus.Registered;
                        break;
                    }
                    else
                    {
                        throw new InvalidOperationException("Failed to register.");
                    }
                }
            }
            finally
            {
                _waiters.TryRemove(uniqueId, out _);
            }
        }

        public void SendMessage(string requestType, string? uri, object? payload, string? uniqueId = null, Action<JsonDocument>? callback = null, bool isSubscription = false)
        {
            uniqueId ??= Guid.NewGuid().ToString();

            if (callback != null)
            {
                var createdTime = isSubscription ? (DateTime?)null : DateTime.UtcNow;
                _waiters[uniqueId] = new Waiter(callback, createdTime);
            }

            var msgObj = new Dictionary<string, object>
            {
                ["type"] = requestType,
                ["id"] = uniqueId
            };
            if (uri != null) msgObj["uri"] = uri;
            if (payload != null) msgObj["payload"] = payload;

            var jsonString = JsonSerializer.Serialize(msgObj);
            var bytes = Encoding.UTF8.GetBytes(jsonString);

            _ = Task.Run(async () =>
            {
                await _sendLock.WaitAsync();
                try
                {
                    if (_ws.State == WebSocketState.Open)
                    {
                        await _ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None);
                    }
                }
                catch { }
                finally
                {
                    _sendLock.Release();
                }
            });
        }

        public async Task<JsonDocument> RequestAsync(string uri, object? payload, int timeoutSeconds = 60)
        {
            var tcs = new TaskCompletionSource<JsonDocument>(TaskCreationOptions.RunContinuationsAsynchronously);
            var uniqueId = Guid.NewGuid().ToString();

            SendMessage("request", uri, payload, uniqueId, callback: doc =>
            {
                tcs.TrySetResult(doc);
            });

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
            using (cts.Token.Register(() => tcs.TrySetException(new TimeoutException($"Request to {uri} timed out."))))
            {
                return await tcs.Task;
            }
        }

        public string Subscribe(string uri, string uniqueId, Action<JsonElement> callback, object? payload = null)
        {
            void Func(JsonDocument obj)
            {
                if (obj.RootElement.TryGetProperty("payload", out var payloadVal))
                {
                    callback(payloadVal);
                }
                else
                {
                    callback(default);
                }
            }

            _subscribers[uniqueId] = uri;
            SendMessage("subscribe", uri, payload, uniqueId, callback: Func, isSubscription: true);
            return uniqueId;
        }

        public void Unsubscribe(string uniqueId)
        {
            if (!_subscribers.TryRemove(uniqueId, out var uri))
            {
                throw new ArgumentException($"Subscription not found: {uniqueId}");
            }

            _waiters.TryRemove(uniqueId, out _);
            SendMessage("unsubscribe", uri, null);
        }

        private async Task ReceiveLoopAsync()
        {
            var buffer = new byte[4096];
            using var ms = new MemoryStream();

            try
            {
                while (_ws.State == WebSocketState.Open && _receiveCts != null && !_receiveCts.Token.IsCancellationRequested)
                {
                    WebSocketReceiveResult result;
                    ms.SetLength(0);
                    do
                    {
                        result = await _ws.ReceiveAsync(new ArraySegment<byte>(buffer), _receiveCts.Token);
                        if (result.MessageType == WebSocketMessageType.Close)
                        {
                            break;
                        }
                        ms.Write(buffer, 0, result.Count);
                    } while (!result.EndOfMessage);

                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        break;
                    }

                    var bytes = ms.ToArray();
                    var text = Encoding.UTF8.GetString(bytes);

                    try
                    {
                        var doc = JsonDocument.Parse(text);
                        var root = doc.RootElement;
                        if (root.TryGetProperty("id", out var idProp))
                        {
                            var id = idProp.GetString();
                            if (id != null)
                            {
                                ClearOldWaiters();
                                if (_waiters.TryGetValue(id, out var waiter))
                                {
                                    if (waiter.CreatedTime != null)
                                    {
                                        _waiters.TryRemove(id, out _);
                                    }
                                    waiter.Callback(doc);
                                }
                            }
                        }
                    }
                    catch
                    {
                        // Ignore JSON parsing or handling errors
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception) { }
            
            Disconnected?.Invoke();
        }

        private void ClearOldWaiters(double deltaSeconds = 60)
        {
            var now = DateTime.UtcNow;
            foreach (var kvp in _waiters)
            {
                if (kvp.Value.CreatedTime.HasValue && kvp.Value.CreatedTime.Value.AddSeconds(deltaSeconds) < now)
                {
                    _waiters.TryRemove(kvp.Key, out _);
                }
            }
        }

        private static object GetRegistrationPayload(string? clientKey)
        {
            var signedPermissions = new[]
            {
                "TEST_SECURE", "CONTROL_INPUT_TEXT", "CONTROL_MOUSE_AND_KEYBOARD",
                "READ_INSTALLED_APPS", "READ_LGE_SDX", "READ_NOTIFICATIONS", "SEARCH",
                "WRITE_SETTINGS", "WRITE_NOTIFICATION_ALERT", "CONTROL_POWER",
                "READ_CURRENT_CHANNEL", "READ_RUNNING_APPS", "READ_UPDATE_INFO",
                "UPDATE_FROM_REMOTE_APP", "READ_LGE_TV_INPUT_EVENTS", "READ_TV_CURRENT_TIME"
            };

            var permissions = new[]
            {
                "LAUNCH", "LAUNCH_WEBAPP", "APP_TO_APP", "CLOSE", "TEST_OPEN", "TEST_PROTECTED",
                "CONTROL_AUDIO", "CONTROL_DISPLAY", "CONTROL_INPUT_JOYSTICK", "CONTROL_INPUT_MEDIA_RECORDING",
                "CONTROL_INPUT_MEDIA_PLAYBACK", "CONTROL_INPUT_TV", "CONTROL_POWER", "READ_APP_STATUS",
                "READ_CURRENT_CHANNEL", "READ_INPUT_DEVICE_LIST", "READ_NETWORK_STATE", "READ_RUNNING_APPS",
                "READ_TV_CHANNEL_LIST", "WRITE_NOTIFICATION_TOAST", "READ_POWER_STATE", "READ_COUNTRY_INFO",
                "READ_SETTINGS", "CONTROL_TV_SCREEN", "CONTROL_TV_STANBY", "CONTROL_FAVORITE_GROUP",
                "CONTROL_USER_INFO", "CHECK_BLUETOOTH_DEVICE", "CONTROL_BLUETOOTH", "CONTROL_TIMER_INFO",
                "STB_INTERNAL_CONNECTION", "CONTROL_RECORDING", "READ_RECORDING_STATE", "WRITE_RECORDING_LIST",
                "READ_RECORDING_LIST", "READ_RECORDING_SCHEDULE", "WRITE_RECORDING_SCHEDULE", "READ_STORAGE_DEVICE_LIST",
                "READ_TV_PROGRAM_INFO", "CONTROL_BOX_CHANNEL", "READ_TV_ACR_AUTH_TOKEN", "READ_TV_CONTENT_STATE",
                "READ_TV_CURRENT_TIME", "ADD_LAUNCHER_CHANNEL", "SET_CHANNEL_SKIP", "RELEASE_CHANNEL_SKIP",
                "CONTROL_CHANNEL_BLOCK", "DELETE_SELECT_CHANNEL", "CONTROL_CHANNEL_GROUP", "SCAN_TV_CHANNELS",
                "CONTROL_TV_POWER", "CONTROL_WOL"
            };

            var localizedAppNames = new Dictionary<string, string>
            {
                [""] = "LG Remote App",
                ["ko-KR"] = "리모컨 앱",
                ["zxx-XX"] = "ЛГ Rэмotэ AПП"
            };

            var payload = new Dictionary<string, object>
            {
                ["forcePairing"] = false,
                ["manifest"] = new Dictionary<string, object>
                {
                    ["appVersion"] = "1.1",
                    ["manifestVersion"] = 1,
                    ["permissions"] = permissions,
                    ["signatures"] = new[]
                    {
                        new Dictionary<string, object>
                        {
                            ["signature"] = Signature,
                            ["signatureVersion"] = 1
                        }
                    },
                    ["signed"] = new Dictionary<string, object>
                    {
                        ["appId"] = "com.lge.test",
                        ["created"] = "20140509",
                        ["localizedAppNames"] = localizedAppNames,
                        ["localizedVendorNames"] = new Dictionary<string, string> { [""] = "LG Electronics" },
                        ["permissions"] = signedPermissions,
                        ["serial"] = "2f930e2d2cfe083771f68e4fe7bb07",
                        ["vendorId"] = "com.lge"
                    }
                },
                ["pairingType"] = "PROMPT"
            };

            if (clientKey != null)
            {
                payload["client-key"] = clientKey;
            }

            return payload;
        }

        public void Dispose()
        {
            _ws.Dispose();
            _receiveCts?.Dispose();
            _sendLock.Dispose();
        }
    }

    public interface IWebSocket : IDisposable
    {
        WebSocketState State { get; }
        Task ConnectAsync(Uri uri, CancellationToken cancellationToken);
        Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken);
        Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken);
        Task CloseAsync(WebSocketCloseStatus closeStatus, string statusDescription, CancellationToken cancellationToken);
    }

    public class SystemWebSocket : IWebSocket
    {
        public ClientWebSocket Client { get; }

        public SystemWebSocket(ClientWebSocket client)
        {
            Client = client;
        }

        public WebSocketState State => Client.State;

        public Task ConnectAsync(Uri uri, CancellationToken cancellationToken) => Client.ConnectAsync(uri, cancellationToken);
        public Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken) => Client.SendAsync(buffer, messageType, endOfMessage, cancellationToken);
        public Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken) => Client.ReceiveAsync(buffer, cancellationToken);
        public Task CloseAsync(WebSocketCloseStatus closeStatus, string statusDescription, CancellationToken cancellationToken) => Client.CloseAsync(closeStatus, statusDescription, cancellationToken);
        public void Dispose() => Client.Dispose();
    }
}
