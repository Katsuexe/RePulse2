using WebOsTv.Web;

namespace WebOsTv.Web.Endpoints
{
    internal static class SessionEndpoints
    {
        internal static void Map(WebApplication app)
        {
            app.MapGet("/api/status", GetStatus);
            app.MapGet("/api/events", HandleEvents);
            app.MapPost("/api/reconnect", Reconnect);
            app.MapPost("/api/connect", Connect);
            app.MapPost("/api/disconnect", Disconnect);
            app.MapGet("/api/tv-profiles", GetTvProfiles);
            app.MapGet("/api/discover", Discover);
        }

        private static IResult GetStatus(RemoteSession session)
            => Results.Ok(new { connected = session.IsConnected, host = session.Host, keyboardVisible = session.KeyboardVisible });

        private static async Task HandleEvents(HttpContext ctx, RemoteSession session)
        {
            ctx.Response.Headers.Append("Content-Type", "text/event-stream");
            ctx.Response.Headers.Append("Cache-Control", "no-cache");
            ctx.Response.Headers.Append("Connection", "keep-alive");

            // Envoi de l'état initial
            await SendStatusAsync(ctx.Response, session);

            var tcs = new TaskCompletionSource();
            using var reg = ctx.RequestAborted.Register(() => tcs.TrySetResult());

            void OnStatusChanged(RemoteSession s)
            {
                _ = SendStatusAsync(ctx.Response, s);
            }

            session.StatusChanged += OnStatusChanged;
            try
            {
                await tcs.Task; // Attend la déconnexion du client
            }
            finally
            {
                session.StatusChanged -= OnStatusChanged;
            }
        }

        private static async Task SendStatusAsync(HttpResponse response, RemoteSession session)
        {
            try
            {
                var data = System.Text.Json.JsonSerializer.Serialize(new 
                { 
                    connected = session.IsConnected, 
                    host = session.Host, 
                    keyboardVisible = session.KeyboardVisible 
                });
                await response.WriteAsync($"data: {data}\n\n");
                await response.Body.FlushAsync();
            }
            catch
            {
                // Ignore (client parti)
            }
        }

        private static async Task<IResult> Reconnect(RemoteSession session)
        {
            try
            {
                var ok = await session.TryAutoReconnectAsync();
                return ok
                    ? Results.Ok(new { connected = true, host = session.Host })
                    : Results.Problem("Aucune TV enregistrée à reconnecter, ou TV injoignable.");
            }
            catch (Exception ex)
            {
                return Results.Problem(ex.Message);
            }
        }

        private static async Task<IResult> Connect(RemoteSession session, ConnectRequest req)
        {
            try
            {
                await session.ConnectAsync(req.Host, req.Secure);
                return Results.Ok(new { connected = true, host = session.Host });
            }
            catch (Exception ex)
            {
                return Results.Problem(ex.Message);
            }
        }

        private static async Task<IResult> Disconnect(RemoteSession session)
        {
            await session.DisconnectAsync();
            return Results.Ok(new { connected = false });
        }

        private static IResult GetTvProfiles(AppDatabase db)
            => Results.Ok(db.ListTvProfiles());

        private static async Task<IResult> Discover()
        {
            try
            {
                var hosts = await WebOsTv.DiscoveryService.DiscoverAsync(hosts: true);
                return Results.Ok(hosts.OrderBy(h => h).ToList());
            }
            catch (Exception ex)
            {
                return Results.Problem(ex.Message);
            }
        }
    }
}
