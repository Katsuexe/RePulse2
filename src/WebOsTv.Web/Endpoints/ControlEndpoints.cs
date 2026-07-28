using WebOsTv;
using WebOsTv.Web;

namespace WebOsTv.Web.Endpoints
{
    internal static class ControlEndpoints
    {
        internal static void Map(WebApplication app)
        {
            app.MapPost("/api/button", Button);
            app.MapPost("/api/type", Type);
            app.MapPost("/api/delete", Delete);
            app.MapPost("/api/volume", Volume);
            app.MapPost("/api/mute", Mute);
            app.MapPost("/api/notify", Notify);
            app.MapPost("/api/power-off", PowerOff);
            app.MapPost("/api/mouse/move", MouseMove);
            app.MapPost("/api/mouse/click", MouseClick);
            app.MapPost("/api/mouse/scroll", MouseScroll);
            app.MapGet("/api/apps", GetApps);
            app.MapPost("/api/launch", Launch);
        }

        private static async Task<IResult> Button(RemoteSession session, ButtonRequest req)
        {
            try
            {
                await session.SendButtonAsync(req.Name);
                return Results.Ok();
            }
            catch (Exception ex) { return Results.Problem(ex.Message); }
        }

        private static async Task<IResult> Type(RemoteSession session, TypeRequest req)
        {
            try
            {
                await session.TypeAsync(req.Text);
                return Results.Ok();
            }
            catch (Exception ex) { return Results.Problem(ex.Message); }
        }

        private static async Task<IResult> Delete(RemoteSession session, DeleteRequest req)
        {
            try
            {
                await session.DeleteAsync(req.Count <= 0 ? 1 : req.Count);
                return Results.Ok();
            }
            catch (Exception ex) { return Results.Problem(ex.Message); }
        }

        private static async Task<IResult> Volume(RemoteSession session, VolumeRequest req)
        {
            try
            {
                await session.SetVolumeAsync(req.Value);
                return Results.Ok();
            }
            catch (Exception ex) { return Results.Problem(ex.Message); }
        }

        private static async Task<IResult> Mute(RemoteSession session, MuteRequest req)
        {
            try
            {
                await session.MuteAsync(req.Value);
                return Results.Ok();
            }
            catch (Exception ex) { return Results.Problem(ex.Message); }
        }

        private static async Task<IResult> Notify(RemoteSession session, NotifyRequest req)
        {
            try
            {
                await session.NotifyAsync(req.Message);
                return Results.Ok();
            }
            catch (Exception ex) { return Results.Problem(ex.Message); }
        }

        private static async Task<IResult> PowerOff(RemoteSession session)
        {
            try
            {
                await session.PowerOffAsync();
                return Results.Ok();
            }
            catch (Exception ex) { return Results.Problem(ex.Message); }
        }

        private static async Task<IResult> MouseMove(RemoteSession session, MoveRequest req)
        {
            try
            {
                await session.MouseMoveAsync((int)Math.Round(req.Dx), (int)Math.Round(req.Dy), req.Drag);
                return Results.Ok();
            }
            catch (Exception ex) { return Results.Problem(ex.Message); }
        }

        private static async Task<IResult> MouseClick(RemoteSession session)
        {
            try
            {
                await session.MouseClickAsync();
                return Results.Ok();
            }
            catch (Exception ex) { return Results.Problem(ex.Message); }
        }

        private static async Task<IResult> MouseScroll(RemoteSession session, ScrollRequest req)
        {
            try
            {
                await session.MouseScrollAsync((int)Math.Round(req.Dx), (int)Math.Round(req.Dy));
                return Results.Ok();
            }
            catch (Exception ex) { return Results.Problem(ex.Message); }
        }

        private static async Task<IResult> GetApps(RemoteSession session)
        {
            try
            {
                // listLaunchPoints reproduit l'ordre réel de l'écran d'accueil de la TV
                // (y compris après réarrangement manuel des tuiles) ; listApps ne
                // renvoie que le catalogue brut, dans un ordre qui ne correspond pas
                // forcément à ce que l'utilisateur voit sur sa TV. On retombe sur
                // listApps si jamais un firmware plus ancien ne supporte pas l'appel.
                List<Application> apps;
                try
                {
                    apps = await session.ListLaunchPointsAsync();
                }
                catch
                {
                    apps = await session.ListAppsAsync();
                }

                var result = apps.Select(a => new
                {
                    id    = a.Id,
                    title = a.Title,
                    icon  = GetStringField(a.Data, "icon") ?? GetStringField(a.Data, "largeIcon")
                });
                return Results.Ok(result);
            }
            catch (Exception ex)
            {
                return Results.Problem(ex.Message);
            }
        }

        private static async Task<IResult> Launch(RemoteSession session, LaunchRequest req)
        {
            try
            {
                await session.LaunchAsync(req.AppId);
                return Results.Ok();
            }
            catch (Exception ex) { return Results.Problem(ex.Message); }
        }

        // Lit un champ string dans le dictionnaire de données d'une app.
        // La valeur peut être un JsonElement (désérialisation JSON générique) ou
        // un objet quelconque — on tente GetString() puis ToString() en fallback.
        private static string? GetStringField(Dictionary<string, object> data, string key)
        {
            if (!data.TryGetValue(key, out var val)) return null;
            if (val is System.Text.Json.JsonElement el)
                return el.ValueKind == System.Text.Json.JsonValueKind.String ? el.GetString() : null;
            return val?.ToString();
        }
    }
}
