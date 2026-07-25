using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace WebOsTv.Tests
{
    public class ConnectionTests
    {
        [Fact]
        public void TestUniqueId()
        {
            var mockWs = new MockWebSocket();
            using var client = new WebOsTvClient("127.0.0.1", secure: false, ws: mockWs);
            
            client.SendMessage("req", "uri", new Dictionary<string, string> { ["item"] = "payload" }, uniqueId: "!23");

            var sent = mockWs.SentMessages.Take();
            var doc = JsonDocument.Parse(sent);
            var root = doc.RootElement;

            Assert.Equal("!23", root.GetProperty("id").GetString());
            Assert.Equal("req", root.GetProperty("type").GetString());
            Assert.Equal("uri", root.GetProperty("uri").GetString());
            Assert.Equal("payload", root.GetProperty("payload").GetProperty("item").GetString());
        }

        [Fact]
        public async Task TestSendCallback()
        {
            var mockWs = new MockWebSocket();
            using var client = new WebOsTvClient("127.0.0.1", secure: false, ws: mockWs);
            await client.ConnectAsync();

            var responseTcs = new TaskCompletionSource<JsonDocument>();
            client.SendMessage("req", "uri", new Dictionary<string, string> { ["item"] = "payload" }, uniqueId: "1", callback: doc =>
            {
                responseTcs.SetResult(doc);
            });

            mockWs.MessagesToReceive.Add("{\"id\": \"1\", \"test\": \"test\"}");

            var responseDoc = await responseTcs.Task;
            Assert.Equal("test", responseDoc.RootElement.GetProperty("test").GetString());
        }

        [Fact]
        public void TestSendMinimumParams()
        {
            var mockWs = new MockWebSocket();
            using var client = new WebOsTvClient("127.0.0.1", secure: false, ws: mockWs);

            client.SendMessage("req", "uri", null, uniqueId: "1");

            var sent = mockWs.SentMessages.Take();
            var doc = JsonDocument.Parse(sent);
            var root = doc.RootElement;

            Assert.Equal("1", root.GetProperty("id").GetString());
            Assert.Equal("req", root.GetProperty("type").GetString());
            Assert.Equal("uri", root.GetProperty("uri").GetString());
            Assert.False(root.TryGetProperty("payload", out _));
        }

        [Fact]
        public async Task TestMultipleSend()
        {
            var mockWs = new MockWebSocket();
            using var client = new WebOsTvClient("127.0.0.1", secure: false, ws: mockWs);
            await client.ConnectAsync();

            var t1 = client.RequestAsync("uri", null);
            var sent1 = mockWs.SentMessages.Take();
            var id1 = JsonDocument.Parse(sent1).RootElement.GetProperty("id").GetString()!;

            var t2 = client.RequestAsync("uri", null);
            var sent2 = mockWs.SentMessages.Take();
            var id2 = JsonDocument.Parse(sent2).RootElement.GetProperty("id").GetString()!;

            mockWs.MessagesToReceive.Add($"{{\"id\": \"{id2}\", \"test\": \"test2\"}}");
            mockWs.MessagesToReceive.Add($"{{\"id\": \"{id1}\", \"test\": \"test1\"}}");

            var res2 = await t2;
            var res1 = await t1;

            Assert.Equal("test1", res1.RootElement.GetProperty("test").GetString());
            Assert.Equal("test2", res2.RootElement.GetProperty("test").GetString());
        }

        [Fact]
        public async Task TestSubscription()
        {
            var mockWs = new MockWebSocket();
            using var client = new WebOsTvClient("127.0.0.1", secure: false, ws: mockWs);
            await client.ConnectAsync();

            var results = new List<JsonElement>();
            var receivedEvent = new SemaphoreSlim(0, 10);

            client.Subscribe("unique_uri", "123", el =>
            {
                results.Add(el);
                receivedEvent.Release();
            });

            mockWs.MessagesToReceive.Add("{\"id\": \"123\", \"payload\": [1]}");
            mockWs.MessagesToReceive.Add("{\"id\": \"123\", \"payload\": [2]}");
            mockWs.MessagesToReceive.Add("{\"id\": \"123\", \"payload\": [3]}");

            await receivedEvent.WaitAsync();
            await receivedEvent.WaitAsync();
            await receivedEvent.WaitAsync();

            Assert.Equal(3, results.Count);
            Assert.Equal(1, results[0][0].GetInt32());
            Assert.Equal(2, results[1][0].GetInt32());
            Assert.Equal(3, results[2][0].GetInt32());

            results.Clear();
            client.Unsubscribe("123");

            mockWs.MessagesToReceive.Add("{\"id\": \"123\", \"payload\": [1]}");
            await Task.Delay(100);
            Assert.Empty(results);

            Assert.Throws<ArgumentException>(() => client.Unsubscribe("123"));
        }

        [Fact]
        public async Task TestRegistration()
        {
            var mockWs = new MockWebSocket();
            using var client = new WebOsTvClient("127.0.0.1", secure: false, ws: mockWs);
            await client.ConnectAsync();

            var store = new Dictionary<string, string>();
            var regTask = Task.Run(async () =>
            {
                var statuses = new List<RegistrationStatus>();
                await foreach (var s in client.RegisterAsync(store, timeoutSeconds: 5))
                {
                    statuses.Add(s);
                }
                return statuses;
            });

            var sent = mockWs.SentMessages.Take();
            var root = JsonDocument.Parse(sent).RootElement;
            Assert.Equal("register", root.GetProperty("type").GetString());
            Assert.False(root.GetProperty("payload").TryGetProperty("client-key", out _));

            mockWs.MessagesToReceive.Add("{\"id\": \"" + root.GetProperty("id").GetString() + "\", \"payload\": {\"pairingType\": \"PROMPT\"}}");
            mockWs.MessagesToReceive.Add("{\"id\": \"" + root.GetProperty("id").GetString() + "\", \"type\": \"registered\", \"payload\": {\"client-key\": \"xyz\"}}");

            var results = await regTask;

            Assert.Equal(2, results.Count);
            Assert.Equal(RegistrationStatus.Prompted, results[0]);
            Assert.Equal(RegistrationStatus.Registered, results[1]);
            Assert.Equal("xyz", store["client_key"]);
        }
    }
}
