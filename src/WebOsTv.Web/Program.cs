using WebOsTv.Web;

var builder = WebApplication.CreateBuilder(args);

// Dossier de données stable : ~/WebOsTv.Web/data/webostv.db, indépendant du
// dossier de sortie du build (Debug/Release), contrairement à AppContext.BaseDirectory.
var dataDir = Path.Combine(builder.Environment.ContentRootPath, "data");
var db = new AppDatabase(dataDir);
builder.Services.AddSingleton(db);
builder.Services.AddSingleton(new RemoteSession(db));

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/status", (RemoteSession session) =>
    Results.Ok(new { connected = session.IsConnected, host = session.Host }));

app.MapGet("/api/tv-profiles", (AppDatabase db) => Results.Ok(db.ListTvProfiles()));

app.MapGet("/api/keybindings", (AppDatabase db) => Results.Ok(db.GetKeyBindings()));

app.MapPost("/api/keybindings", (AppDatabase db, KeyBindingRequest req) =>
{
    db.SetKeyBinding(req.Key, req.Action);
    return Results.Ok();
});

app.MapDelete("/api/keybindings/{key}", (AppDatabase db, string key) =>
{
    db.DeleteKeyBinding(key);
    return Results.Ok();
});

app.MapGet("/api/discover", async () =>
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
});

app.MapPost("/api/connect", async (RemoteSession session, ConnectRequest req) =>
{
    try
    {
        await session.ConnectAsync(req.Host, req.Secure);
        return Results.Ok(new { connected = true, host = session.Host });
    }
    catch (Exception ex)
    {
        // DIAGNOSTIC TEMPORAIRE : affiche la stack trace complète + les
        // InnerException en cascade, dans la console serveur ET dans la
        // réponse HTTP, pour identifier la vraie cause de l'échec de connexion.
        Console.Error.WriteLine("=== /api/connect a échoué ===");
        var current = ex;
        var depth = 0;
        while (current != null)
        {
            Console.Error.WriteLine($"[{depth}] {current.GetType().FullName}: {current.Message}");
            Console.Error.WriteLine(current.StackTrace);
            current = current.InnerException;
            depth++;
        }
        Console.Error.WriteLine("=============================");

        return Results.Problem(detail: ex.ToString(), title: ex.GetType().FullName);
    }
});

app.MapPost("/api/disconnect", async (RemoteSession session) =>
{
    await session.DisconnectAsync();
    return Results.Ok(new { connected = false });
});

app.MapPost("/api/button", async (RemoteSession session, ButtonRequest req) =>
{
    try
    {
        await session.SendButtonAsync(req.Name);
        return Results.Ok();
    }
    catch (Exception ex)
    {
        return Results.Problem(ex.Message);
    }
});

app.MapPost("/api/volume", async (RemoteSession session, VolumeRequest req) =>
{
    try
    {
        await session.SetVolumeAsync(req.Value);
        return Results.Ok();
    }
    catch (Exception ex)
    {
        return Results.Problem(ex.Message);
    }
});

app.MapPost("/api/mute", async (RemoteSession session, MuteRequest req) =>
{
    try
    {
        await session.MuteAsync(req.Value);
        return Results.Ok();
    }
    catch (Exception ex)
    {
        return Results.Problem(ex.Message);
    }
});

app.MapPost("/api/notify", async (RemoteSession session, NotifyRequest req) =>
{
    try
    {
        await session.NotifyAsync(req.Message);
        return Results.Ok();
    }
    catch (Exception ex)
    {
        return Results.Problem(ex.Message);
    }
});

app.MapPost("/api/power-off", async (RemoteSession session) =>
{
    try
    {
        await session.PowerOffAsync();
        return Results.Ok();
    }
    catch (Exception ex)
    {
        return Results.Problem(ex.Message);
    }
});

app.MapGet("/api/apps", async (RemoteSession session) =>
{
    try
    {
        var apps = await session.ListAppsAsync();
        return Results.Ok(apps.Select(a => new { id = a.Id, title = a.Title }));
    }
    catch (Exception ex)
    {
        return Results.Problem(ex.Message);
    }
});

app.MapPost("/api/launch", async (RemoteSession session, LaunchRequest req) =>
{
    try
    {
        await session.LaunchAsync(req.AppId);
        return Results.Ok();
    }
    catch (Exception ex)
    {
        return Results.Problem(ex.Message);
    }
});

app.MapPost("/api/mouse/move", async (RemoteSession session, MoveRequest req) =>
{
    try
    {
        await session.MouseMoveAsync(req.Dx, req.Dy, req.Drag);
        return Results.Ok();
    }
    catch (Exception ex)
    {
        return Results.Problem(ex.Message);
    }
});

app.MapPost("/api/mouse/click", async (RemoteSession session) =>
{
    try
    {
        await session.MouseClickAsync();
        return Results.Ok();
    }
    catch (Exception ex)
    {
        return Results.Problem(ex.Message);
    }
});

app.MapPost("/api/mouse/scroll", async (RemoteSession session, ScrollRequest req) =>
{
    try
    {
        await session.MouseScrollAsync(req.Dx, req.Dy);
        return Results.Ok();
    }
    catch (Exception ex)
    {
        return Results.Problem(ex.Message);
    }
});

app.Run();

record ConnectRequest(string Host, bool Secure);
record ButtonRequest(string Name);
record VolumeRequest(int Value);
record MuteRequest(bool Value);
record NotifyRequest(string Message);
record LaunchRequest(string AppId);
record MoveRequest(int Dx, int Dy, int Drag = 0);
record ScrollRequest(int Dx, int Dy);
record KeyBindingRequest(string Key, string Action);
