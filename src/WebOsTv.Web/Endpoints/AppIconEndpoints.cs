using WebOsTv.Web;

namespace WebOsTv.Web.Endpoints
{
    internal static class AppIconEndpoints
    {
        internal static void Map(WebApplication app)
        {
            app.MapGet("/api/app-icon", GetAppIcon);
            app.MapPost("/api/app-icons/refresh", RefreshIconCache);
        }

        // Sert (et met en cache) une icône d'app. La TV renvoie ces icônes en
        // https://<ip>:3001/... avec un certificat auto-signé que le navigateur
        // refuse pour une balise <img> — on passe donc par ce proxy, qui peut
        // ignorer cette validation comme le fait déjà WebOsTvClient pour le wss.
        private static async Task<IResult> GetAppIcon(AppDatabase db, string url)
        {
            try
            {
                var cached = db.GetCachedIcon(url);
                if (cached != null)
                {
                    // Cache négatif : on a déjà constaté que la TV refuse cette icône,
                    // pas la peine de retenter le réseau à chaque ouverture de la vue Apps.
                    if (cached.Failed) return Results.NotFound();
                    return Results.File(cached.Bytes, cached.ContentType);
                }

                using var handler = new HttpClientHandler
                {
                    // La TV sert ses icônes en HTTPS avec un certificat auto-signé non fiable :
                    // la validation est désactivée intentionnellement pour ce seul client
                    // interne (proxy d'icônes). Aucune donnée sensible n'est échangée ici.
                    ServerCertificateCustomValidationCallback = (msg, cert, chain, errors) => true // NOSONAR S4830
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
        }

        private static IResult RefreshIconCache(AppDatabase db)
        {
            // Vide le cache d'icônes : la prochaine ouverture de la vue Apps
            // retéléchargera chaque icône depuis la TV au lieu de servir le cache.
            db.ClearIconCache();
            return Results.Ok();
        }
    }
}
