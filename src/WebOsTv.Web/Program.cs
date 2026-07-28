using System.Globalization;
using WebOsTv;
using WebOsTv.Web;

var builder = WebApplication.CreateBuilder(args);

// Dossier de données stable : ~/WebOsTv.Web/data/webostv.db, indépendant du
// dossier de sortie du build (Debug/Release), contrairement à AppContext.BaseDirectory.
var dataDir = Path.Combine(builder.Environment.ContentRootPath, "data");
var db = new AppDatabase(dataDir);
builder.Services.AddSingleton(db);
builder.Services.AddSingleton(new RemoteSession(db));

// Résolution du port d'écoute HTTP :
//   1. Argument --port <n>  (prioritaire, ex: dotnet run --port 8080)
//   2. Valeur stockée en base (clé http_port, modifiable via /api/settings/port)
//   3. Défaut AppDatabase.DefaultHttpPort (80)
var portArg = args
    .SkipWhile(a => a != "--port")
    .Skip(1)
    .FirstOrDefault();
var effectivePort = int.TryParse(portArg, out var parsedPort)
                    && parsedPort >= AppDatabase.HttpPortMin
                    && parsedPort <= AppDatabase.HttpPortMax
    ? parsedPort
    : db.GetPort();
Console.WriteLine($"[startup] Port HTTP : {effectivePort}");
builder.WebHost.UseUrls($"http://0.0.0.0:{effectivePort}");

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

// Reconnexion auto à la dernière TV connue (lue en base), tentée au
// démarrage du serveur sans bloquer le lancement de l'API : si la TV est
// éteinte ou injoignable, l'échec est simplement logué et l'utilisateur
// retombe sur l'écran de connexion comme avant. La client_key étant déjà
// enregistrée, la reconnexion ne redemande pas d'appairage sur la TV.
_ = Task.Run(async () =>
{
    try
    {
        var session = app.Services.GetRequiredService<RemoteSession>();
        var reconnected = await session.TryAutoReconnectAsync();
        Console.WriteLine(reconnected
            ? $"[startup] Reconnecté automatiquement à {session.Host}"
            : "[startup] Pas de reconnexion automatique (aucune TV enregistrée, ou injoignable).");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[startup] Échec de la reconnexion automatique : {ex.Message}");
    }
});

app.MapGet("/api/status", (RemoteSession session) =>
    Results.Ok(new { connected = session.IsConnected, host = session.Host, keyboardVisible = session.KeyboardVisible }));

app.MapPost("/api/reconnect", async (RemoteSession session) =>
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
});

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

// Dictionnaire des actions TV disponibles (groupées), pour peupler le
// sélecteur d'action de la vue Paramètres > Touches. Voir AppDatabase.GetTvActions.
app.MapGet("/api/tv-actions", (AppDatabase db) =>
    Results.Ok(db.GetTvActions().Select(g => new { group = g.Group, actions = g.Actions })));

// Réglages applicatifs courants + bornes/pas de sensibilité, en un seul
// appel : évite au client de dupliquer SensitivityMin/Max/Step (source
// unique de vérité côté serveur, cf. AppDatabase).
app.MapGet("/api/settings", (AppDatabase db) => Results.Ok(new
{
    mouseSensitivity = db.GetSettingDouble(AppDatabase.SettingMouseSensitivity, 1),
    scrollSensitivity = db.GetSettingDouble(AppDatabase.SettingScrollSensitivity, 0.5),
    scrollInvert = db.GetSettingBool(AppDatabase.SettingScrollInvert, false),
    theme = db.GetTheme(),
    sensitivityMin = AppDatabase.SensitivityMin,
    sensitivityMax = AppDatabase.SensitivityMax,
    sensitivityStep = AppDatabase.SensitivityStep,
}));

app.MapPost("/api/settings/mouse-sensitivity", (AppDatabase db, SensitivityRequest req) =>
{
    // Toujours re-arrondi/borné ici (cf. AppDatabase.ClampSensitivity), quelle
    // que soit la valeur reçue : le curseur natif <input type=range step=...>
    // du client snappe déjà correctement, mais on ne fait jamais confiance à
    // une valeur venue du réseau (client altéré, bug d'arrondi flottant, etc.).
    var value = AppDatabase.ClampSensitivity(req.Value);
    db.SetSetting(AppDatabase.SettingMouseSensitivity, value.ToString(CultureInfo.InvariantCulture));
    return Results.Ok(new { value });
});

app.MapPost("/api/settings/scroll-sensitivity", (AppDatabase db, SensitivityRequest req) =>
{
    var value = AppDatabase.ClampSensitivity(req.Value);
    db.SetSetting(AppDatabase.SettingScrollSensitivity, value.ToString(CultureInfo.InvariantCulture));
    return Results.Ok(new { value });
});

app.MapPost("/api/settings/scroll-invert", (AppDatabase db, ScrollInvertRequest req) =>
{
    db.SetSetting(AppDatabase.SettingScrollInvert, req.Value ? "1" : "0");
    return Results.Ok(new { value = req.Value });
});


app.MapPost("/api/settings/theme", (AppDatabase db, ThemeRequest req) =>
{
    // Le serveur re-normalise systématiquement (défense en profondeur) :
    // toute valeur inconnue retombe sur "dark" plutôt que d'être stockée
    // telle quelle et casser l'application du thème côté client.
    var value = db.SetTheme(req.Value);
    return Results.Ok(new { value });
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
        return Results.Problem(ex.Message);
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

app.MapPost("/api/type", async (RemoteSession session, TypeRequest req) =>
{
    try
    {
        await session.TypeAsync(req.Text);
        return Results.Ok();
    }
    catch (Exception ex)
    {
        return Results.Problem(ex.Message);
    }
});

app.MapPost("/api/delete", async (RemoteSession session, DeleteRequest req) =>
{
    try
    {
        await session.DeleteAsync(req.Count <= 0 ? 1 : req.Count);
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
            id = a.Id,
            title = a.Title,
            icon = GetStringField(a.Data, "icon") ?? GetStringField(a.Data, "largeIcon")
        });
        return Results.Ok(result);
    }
    catch (Exception ex)
    {
        return Results.Problem(ex.Message);
    }
});

static string? GetStringField(Dictionary<string, object> data, string key)
{
    if (data.TryGetValue(key, out var val))
    {
        if (val is System.Text.Json.JsonElement el)
        {
            return el.ValueKind == System.Text.Json.JsonValueKind.String ? el.GetString() : null;
        }
        return val?.ToString();
    }
    return null;
}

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
        await session.MouseMoveAsync((int)Math.Round(req.Dx), (int)Math.Round(req.Dy), req.Drag);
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
        await session.MouseScrollAsync((int)Math.Round(req.Dx), (int)Math.Round(req.Dy));
        return Results.Ok();
    }
    catch (Exception ex)
    {
        return Results.Problem(ex.Message);
    }
});

app.MapGet("/api/app-icon", async (AppDatabase db, string url) =>
{
    // Sert (et met en cache) une icône d'app. La TV renvoie ces icônes en
    // https://<ip>:3001/... avec un certificat auto-signé que le navigateur
    // refuse pour une balise <img> — on passe donc par ce proxy, qui peut
    // ignorer cette validation comme le fait déjà WebOsTvClient pour le wss.
    try
    {
        var cached = db.GetCachedIcon(url);
        if (cached != null)
        {
            // Cache négatif : on a déjà constaté que la TV refuse cette icône,
            // pas la peine de retenter le réseau à chaque ouverture de la vue Apps.
            if (cached.Failed)
            {
                return Results.NotFound();
            }
            return Results.File(cached.Bytes, cached.ContentType);
        }

        using var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (msg, cert, chain, errors) => true
        };
        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(8) };
        var response = await http.GetAsync(url);
        if (!response.IsSuccessStatusCode)
        {
            // Logué explicitement : un vrai code HTTP renvoyé par la TV (souvent
            // un firmware récent qui verrouille l'accès externe à /resources/)
            // est très différent d'une exception réseau/TLS plus bas — sans ce
            // log les deux étaient indistinguables en 404 générique.
            Console.WriteLine($"[app-icon] TV response {(int)response.StatusCode} {response.ReasonPhrase} for {url}");
            db.SaveIconCacheFailure(url);
            return Results.NotFound();
        }

        var bytes = await response.Content.ReadAsByteArrayAsync();
        var contentType = response.Content.Headers.ContentType?.MediaType ?? "image/png";
        db.SaveIconCache(url, bytes, contentType);
        return Results.File(bytes, contentType);
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[app-icon] EXCEPTION ({ex.GetType().Name}) for {url}: {ex.Message}");
        db.SaveIconCacheFailure(url);
        return Results.NotFound();
    }
});

app.MapPost("/api/app-icons/refresh", (AppDatabase db) =>
{
    // Vide le cache d'icônes : la prochaine ouverture de la vue Apps
    // retéléchargera chaque icône depuis la TV au lieu de servir le cache.
    db.ClearIconCache();
    return Results.Ok();
});

// Lecture et modification du port HTTP (pris en compte au prochain redémarrage).
app.MapGet("/api/settings/port", (AppDatabase db) =>
    Results.Ok(new
    {
        port    = db.GetPort(),
        current = effectivePort,
        min     = AppDatabase.HttpPortMin,
        max     = AppDatabase.HttpPortMax,
        note    = "Le changement de port prend effet au prochain redémarrage du serveur."
    }));

app.MapPost("/api/settings/port", (PortRequest req, AppDatabase db) =>
{
    try
    {
        var saved = db.SetPort(req.Port);
        return Results.Ok(new
        {
            port    = saved,
            current = effectivePort,
            note    = "Le changement de port prend effet au prochain redémarrage du serveur."
        });
    }
    catch (ArgumentOutOfRangeException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

// Ouverture automatique du navigateur au démarrage.
_ = Task.Run(async () =>
{
    // Courte attente pour laisser Kestrel démarrer et écouter avant d'ouvrir
    // le navigateur, sinon la page peut arriver trop tôt.
    await Task.Delay(800);
    try
    {
        var url = effectivePort == 80
            ? "http://localhost"
            : $"http://localhost:{effectivePort}";
        Console.WriteLine($"[startup] Ouverture du navigateur sur {url}");
        var psi = new System.Diagnostics.ProcessStartInfo
        {
            FileName = url,
            UseShellExecute = true
        };
        System.Diagnostics.Process.Start(psi);
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[startup] Impossible d'ouvrir le navigateur : {ex.Message}");
    }
});

app.Run();

record ConnectRequest(string Host, bool Secure);
record ButtonRequest(string Name);
record TypeRequest(string Text);
record VolumeRequest(int Value);
record MuteRequest(bool Value);
record NotifyRequest(string Message);
record LaunchRequest(string AppId);
record MoveRequest(double Dx, double Dy, int Drag = 0);
record DeleteRequest(int Count = 1);
record ScrollRequest(double Dx, double Dy);
record KeyBindingRequest(string Key, string Action);
// Valeur attendue : nombre à virgule brut envoyé par le curseur de réglage
// (déjà snappé au pas côté client, re-arrondi/borné côté serveur avant écriture,
// cf. AppDatabase.ClampSensitivity).
record SensitivityRequest(double Value);
record ScrollInvertRequest(bool Value);
record ThemeRequest(string Value);
record PortRequest(int Port);
