using System.Globalization;
using WebOsTv.Web;

namespace WebOsTv.Web.Endpoints
{
    internal static class SettingsEndpoints
    {
        internal static void Map(WebApplication app)
        {
            app.MapGet("/api/settings", GetSettings);
            app.MapPost("/api/settings/mouse-sensitivity", SetMouseSensitivity);
            app.MapPost("/api/settings/scroll-sensitivity", SetScrollSensitivity);
            app.MapPost("/api/settings/scroll-invert", SetScrollInvert);
            app.MapPost("/api/settings/theme", SetTheme);
            app.MapPost("/api/settings/ping-interval", SetPingInterval);
            app.MapGet("/api/keybindings", GetKeybindings);
            app.MapPost("/api/keybindings", SetKeybinding);
            app.MapDelete("/api/keybindings/{key}", DeleteKeybinding);
            app.MapGet("/api/tv-actions", GetTvActions);
            app.MapGet("/api/settings/port", GetPort);
            app.MapPost("/api/settings/port", SetPort);
        }

        // Réglages applicatifs courants + bornes/pas de sensibilité, en un seul
        // appel : évite au client de dupliquer SensitivityMin/Max/Step (source
        // unique de vérité côté serveur, cf. AppDatabase).
        private static IResult GetSettings(AppDatabase db)
            => Results.Ok(new
            {
                mouseSensitivity  = db.GetSettingDouble(AppDatabase.SettingMouseSensitivity, 1),
                scrollSensitivity = db.GetSettingDouble(AppDatabase.SettingScrollSensitivity, 0.5),
                scrollInvert      = db.GetSettingBool(AppDatabase.SettingScrollInvert, false),
                theme             = db.GetTheme(),
                pingInterval      = db.GetSettingDouble(AppDatabase.SettingPingInterval, 5),
                sensitivityMin    = AppDatabase.SensitivityMin,
                sensitivityMax    = AppDatabase.SensitivityMax,
                sensitivityStep   = AppDatabase.SensitivityStep,
            });

        private static IResult SetMouseSensitivity(AppDatabase db, SensitivityRequest req)
        {
            // Toujours re-arrondi/borné ici (cf. AppDatabase.ClampSensitivity), quelle
            // que soit la valeur reçue : le curseur natif <input type=range step=...>
            // du client snappe déjà correctement, mais on ne fait jamais confiance à
            // une valeur venue du réseau (client altéré, bug d'arrondi flottant, etc.).
            var value = AppDatabase.ClampSensitivity(req.Value);
            db.SetSetting(AppDatabase.SettingMouseSensitivity, value.ToString(CultureInfo.InvariantCulture));
            return Results.Ok(new { value });
        }

        private static IResult SetScrollSensitivity(AppDatabase db, SensitivityRequest req)
        {
            var value = AppDatabase.ClampSensitivity(req.Value);
            db.SetSetting(AppDatabase.SettingScrollSensitivity, value.ToString(CultureInfo.InvariantCulture));
            return Results.Ok(new { value });
        }

        private static IResult SetScrollInvert(AppDatabase db, ScrollInvertRequest req)
        {
            db.SetSetting(AppDatabase.SettingScrollInvert, req.Value ? "1" : "0");
            return Results.Ok(new { value = req.Value });
        }

        private static IResult SetTheme(AppDatabase db, ThemeRequest req)
        {
            // Le serveur re-normalise systématiquement (défense en profondeur) :
            // toute valeur inconnue retombe sur "dark" plutôt que d'être stockée
            // telle quelle et casser l'application du thème côté client.
            var value = db.SetTheme(req.Value);
            return Results.Ok(new { value });
        }

        private static IResult SetPingInterval(AppDatabase db, PingIntervalRequest req)
        {
            var value = Math.Clamp(Math.Round(req.Value), 1, 60);
            db.SetSetting(AppDatabase.SettingPingInterval, value.ToString(CultureInfo.InvariantCulture));
            return Results.Ok(new { value });
        }

        private static IResult GetKeybindings(AppDatabase db)
            => Results.Ok(db.GetKeyBindings());

        private static IResult SetKeybinding(AppDatabase db, KeyBindingRequest req)
        {
            db.SetKeyBinding(req.Key, req.Action);
            return Results.Ok();
        }

        private static IResult DeleteKeybinding(AppDatabase db, string key)
        {
            db.DeleteKeyBinding(key);
            return Results.Ok();
        }

        // Dictionnaire des actions TV disponibles (groupées), pour peupler le
        // sélecteur d'action de la vue Paramètres > Touches. Voir AppDatabase.GetTvActions.
        private static IResult GetTvActions(AppDatabase db)
            => Results.Ok(db.GetTvActions().Select(g => new { group = g.Group, actions = g.Actions }));

        // Lecture du port HTTP configuré (pris en compte au prochain redémarrage).
        private static IResult GetPort(AppDatabase db, EffectivePort ep)
            => Results.Ok(new
            {
                port    = db.GetPort(),
                current = ep.Value,
                min     = AppDatabase.HttpPortMin,
                max     = AppDatabase.HttpPortMax,
                note    = "Le changement de port prend effet au prochain redémarrage du serveur."
            });

        private static IResult SetPort(PortRequest req, AppDatabase db, EffectivePort ep)
        {
            try
            {
                var saved = db.SetPort(req.Port);
                return Results.Ok(new
                {
                    port    = saved,
                    current = ep.Value,
                    note    = "Le changement de port prend effet au prochain redémarrage du serveur."
                });
            }
            catch (ArgumentOutOfRangeException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        }
    }
}
