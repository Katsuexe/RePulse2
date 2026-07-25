using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Text;
using System.Net.WebSockets;
using Xunit;

namespace WebOsTv.Tests
{
    public class ControlsTests
    {
        [Fact]
        public async Task TestExecCommandBlocking()
        {
            var mockWs = new MockWebSocket();
            using var client = new WebOsTvClient("127.0.0.1", secure: false, ws: mockWs);
            await client.ConnectAsync();

            var system = new SystemControl(client);

            var cmdTask = system.InfoAsync(block: true);

            var sent = mockWs.SentMessages.Take();
            var sentDoc = JsonDocument.Parse(sent);
            var id = sentDoc.RootElement.GetProperty("id").GetString()!;

            mockWs.MessagesToReceive.Add($"{{\"id\": \"{id}\", \"payload\": {{\"returnValue\": true, \"sw_info\": \"1.0\"}}}}");

            var result = await cmdTask;
            Assert.True(result.GetProperty("returnValue").GetBoolean());
            Assert.Equal("1.0", result.GetProperty("sw_info").GetString());
        }

        [Fact]
        public async Task TestExecCommandCallback()
        {
            var mockWs = new MockWebSocket();
            using var client = new WebOsTvClient("127.0.0.1", secure: false, ws: mockWs);
            await client.ConnectAsync();

            var system = new SystemControl(client);

            var tcs = new TaskCompletionSource<(bool status, JsonElement result)>();
            await system.InfoAsync(block: false, callback: (status, res) =>
            {
                tcs.SetResult((status, res));
            });

            var sent = mockWs.SentMessages.Take();
            var sentDoc = JsonDocument.Parse(sent);
            var id = sentDoc.RootElement.GetProperty("id").GetString()!;

            mockWs.MessagesToReceive.Add($"{{\"id\": \"{id}\", \"payload\": {{\"returnValue\": true, \"sw_info\": \"1.0\"}}}}");

            var (ok, result) = await tcs.Task;
            Assert.True(ok);
            Assert.True(result.GetProperty("returnValue").GetBoolean());
            Assert.Equal("1.0", result.GetProperty("sw_info").GetString());
        }

        [Fact]
        public async Task TestExecCommandFailedBlocking()
        {
            var mockWs = new MockWebSocket();
            using var client = new WebOsTvClient("127.0.0.1", secure: false, ws: mockWs);
            await client.ConnectAsync();

            var system = new SystemControl(client);

            var cmdTask = system.InfoAsync(block: true);

            var sent = mockWs.SentMessages.Take();
            var sentDoc = JsonDocument.Parse(sent);
            var id = sentDoc.RootElement.GetProperty("id").GetString()!;

            mockWs.MessagesToReceive.Add($"{{\"id\": \"{id}\", \"payload\": {{\"returnValue\": false, \"errorText\": \"Device Error\"}}}}");

            await Assert.ThrowsAsync<IOException>(async () => await cmdTask);
        }

        [Fact]
        public async Task TestExecCommandCommunicationError()
        {
            var mockWs = new MockWebSocket();
            using var client = new WebOsTvClient("127.0.0.1", secure: false, ws: mockWs);
            await client.ConnectAsync();

            var system = new SystemControl(client);

            var cmdTask = system.InfoAsync(block: true);

            var sent = mockWs.SentMessages.Take();
            var sentDoc = JsonDocument.Parse(sent);
            var id = sentDoc.RootElement.GetProperty("id").GetString()!;

            mockWs.MessagesToReceive.Add($"{{\"id\": \"{id}\", \"type\": \"error\", \"error\": \"Comm Fail\"}}");

            await Assert.ThrowsAsync<IOException>(async () => await cmdTask);
        }

        [Fact]
        public async Task TestMediaControlMuteAndVolume()
        {
            var mockWs = new MockWebSocket();
            using var client = new WebOsTvClient("127.0.0.1", secure: false, ws: mockWs);
            await client.ConnectAsync();

            var media = new MediaControl(client);

            _ = media.MuteAsync(true, block: false);
            var sent = mockWs.SentMessages.Take();
            var root = JsonDocument.Parse(sent).RootElement;
            Assert.Equal("ssap://audio/setMute", root.GetProperty("uri").GetString());
            Assert.True(root.GetProperty("payload").GetProperty("mute").GetBoolean());

            _ = media.MuteAsync(false, block: false);
            sent = mockWs.SentMessages.Take();
            root = JsonDocument.Parse(sent).RootElement;
            Assert.False(root.GetProperty("payload").GetProperty("mute").GetBoolean());

            _ = media.SetVolumeAsync(30, block: false);
            sent = mockWs.SentMessages.Take();
            root = JsonDocument.Parse(sent).RootElement;
            Assert.Equal("ssap://audio/setVolume", root.GetProperty("uri").GetString());
            Assert.Equal(30, root.GetProperty("payload").GetProperty("volume").GetInt32());

            _ = media.VolumeUpAsync(block: false);
            sent = mockWs.SentMessages.Take();
            root = JsonDocument.Parse(sent).RootElement;
            Assert.Equal("ssap://audio/volumeUp", root.GetProperty("uri").GetString());
        }

        [Fact]
        public async Task TestSystemControlNotify()
        {
            var mockWs = new MockWebSocket();
            using var client = new WebOsTvClient("127.0.0.1", secure: false, ws: mockWs);
            await client.ConnectAsync();

            var system = new SystemControl(client);

            _ = system.NotifyAsync("test", block: false);
            var sent = mockWs.SentMessages.Take();
            var root = JsonDocument.Parse(sent).RootElement;
            Assert.Equal("ssap://system.notifications/createToast", root.GetProperty("uri").GetString());
            Assert.Equal("test", root.GetProperty("payload").GetProperty("message").GetString());
            Assert.Equal(JsonValueKind.Null, root.GetProperty("payload").GetProperty("iconData").ValueKind);

            var data = Encoding.UTF8.GetBytes("mydata");
            _ = system.NotifyAsync("test", iconBytes: data, iconExt: "png", block: false);
            sent = mockWs.SentMessages.Take();
            root = JsonDocument.Parse(sent).RootElement;
            Assert.Equal(Convert.ToBase64String(data), root.GetProperty("payload").GetProperty("iconData").GetString());
            Assert.Equal("png", root.GetProperty("payload").GetProperty("iconExtension").GetString());
        }

        [Fact]
        public async Task TestApplicationControl()
        {
            var mockWs = new MockWebSocket();
            using var client = new WebOsTvClient("127.0.0.1", secure: false, ws: mockWs);
            await client.ConnectAsync();

            var appControl = new ApplicationControl(client);

            var listTask = appControl.ListAppsAsync(block: true);
            var sent = mockWs.SentMessages.Take();
            var id = JsonDocument.Parse(sent).RootElement.GetProperty("id").GetString()!;

            mockWs.MessagesToReceive.Add($"{{\"id\": \"{id}\", \"payload\": {{\"returnValue\": true, \"apps\": [{{\"id\": \"1\", \"title\": \"App1\"}}]}}}}");
            var list = await listTask;
            Assert.Single(list);
            Assert.Equal("1", list[0].Id);
            Assert.Equal("App1", list[0].Title);

            var app = new Application(new Dictionary<string, object> { ["id"] = "123" });
            _ = appControl.LaunchAsync(app, contentId: "1", parameters: new Dictionary<string, object> { ["a"] = "b" }, block: false);
            sent = mockWs.SentMessages.Take();
            var root = JsonDocument.Parse(sent).RootElement;
            Assert.Equal("ssap://system.launcher/launch", root.GetProperty("uri").GetString());
            var payload = root.GetProperty("payload");
            Assert.Equal("123", payload.GetProperty("id").GetString());
            Assert.Equal("1", payload.GetProperty("contentId").GetString());
            Assert.Equal("b", payload.GetProperty("params").GetProperty("a").GetString());
        }

        [Fact]
        public async Task TestInputControlKeyboard()
        {
            var mockWs = new MockWebSocket();
            using var client = new WebOsTvClient("127.0.0.1", secure: false, ws: mockWs);
            await client.ConnectAsync();

            var input = new InputControl(client);

            _ = input.TypeAsync("hello", block: false);
            var sent = mockWs.SentMessages.Take();
            var root = JsonDocument.Parse(sent).RootElement;
            Assert.Equal("ssap://com.webos.service.ime/insertText", root.GetProperty("uri").GetString());
            Assert.Equal("hello", root.GetProperty("payload").GetProperty("text").GetString());

            _ = input.DeleteAsync(5, block: false);
            sent = mockWs.SentMessages.Take();
            root = JsonDocument.Parse(sent).RootElement;
            Assert.Equal(5, root.GetProperty("payload").GetProperty("count").GetInt32());

            _ = input.EnterAsync(block: false);
            sent = mockWs.SentMessages.Take();
            root = JsonDocument.Parse(sent).RootElement;
            Assert.Equal("ssap://com.webos.service.ime/sendEnterKey", root.GetProperty("uri").GetString());
        }

        [Fact]
        public async Task TestInputControlMouse()
        {
            var mockClientWs = new MockWebSocket();
            using var client = new WebOsTvClient("127.0.0.1", secure: false, ws: mockClientWs);
            await client.ConnectAsync();

            var mockMouseWs = new MockWebSocket();
            var input = new InputControl(client, mouseWsFactory: () => mockMouseWs);

            var connectTask = input.ConnectInputAsync();

            var sent = mockClientWs.SentMessages.Take();
            var id = JsonDocument.Parse(sent).RootElement.GetProperty("id").GetString()!;

            mockClientWs.MessagesToReceive.Add($"{{\"id\": \"{id}\", \"payload\": {{\"returnValue\": true, \"socketPath\": \"ws://127.0.0.1/mouse\"}}}}");

            await connectTask;

            _ = input.MoveAsync(5, 6, drag: 1);
            var mouseSent = mockMouseWs.SentMessages.Take();
            Assert.Equal("type:move\ndx:5\ndy:6\ndown:1\n\n", mouseSent);

            _ = input.ClickAsync();
            mouseSent = mockMouseWs.SentMessages.Take();
            Assert.Equal("type:click\n\n", mouseSent);

            _ = input.LeftAsync();
            mouseSent = mockMouseWs.SentMessages.Take();
            Assert.Equal("type:button\nname:LEFT\n\n", mouseSent);

            await input.DisconnectInputAsync();
            Assert.Equal(WebSocketState.Closed, mockMouseWs.State);
        }
    }
}
