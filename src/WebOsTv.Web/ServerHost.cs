using WebOsTv;
using WebOsTv.Web;
using WebOsTv.Web.Endpoints;

namespace WebOsTv.Web
{
    public static class ServerHost
    {
        public static WebApplication? App { get; private set; }
        public static int EffectivePort { get; private set; }

        public static async Task StartAsync(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Dossier de données stable : ~/WebOsTv.Web/data/webostv.db, indépendant du
            // dossier de sortie du build (Debug/Release), contrairement à AppContext.BaseDirectory.
            var dataDir = Path.Combine(builder.Environment.ContentRootPath, "data");
            var db = new AppDatabase(dataDir);
            builder.Services.AddSingleton(db);
            builder.Services.AddSingleton<RemoteSession>();

            // Résolution du port d'écoute HTTP :
            //   1. Argument --port <n>  (prioritaire, ex: dotnet run --port 8080)
            //   2. Valeur stockée en base (clé http_port, modifiable via /api/settings/port)
            //   3. Défaut AppDatabase.DefaultHttpPort (80)
            var portArg = args.SkipWhile(a => a != "--port").Skip(1).FirstOrDefault();
            var effectivePort = int.TryParse(portArg, out var parsedPort)
                                && parsedPort >= AppDatabase.HttpPortMin
                                && parsedPort <= AppDatabase.HttpPortMax
                ? parsedPort
                : db.GetPort();
            EffectivePort = effectivePort;
            Console.WriteLine($"[startup] Port HTTP : {effectivePort}");

            // HTTP intentionnel : usage local uniquement (LAN/localhost), HTTPS
            // apporterait des contraintes de certificat sans bénéfice de sécurité ici.
            #pragma warning disable S5332  // désactivation intentionnelle — voir commentaire ci-dessus
            builder.WebHost.UseUrls($"http://0.0.0.0:{effectivePort}");
            #pragma warning restore S5332

            // Le port effectif est exposé comme singleton pour que les endpoints
            // /api/settings/port puissent le renvoyer sans capturer de variable locale.
            builder.Services.AddSingleton(new EffectivePort(effectivePort));

            // Seules les origines d'une application embarquée sont autorisées :
            // un site web quelconque ne doit pas pouvoir piloter la TV.
            builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
                .WithOrigins("http://localhost", "https://localhost", "capacitor://localhost",
                             "https://appassets.androidplatform.net")
                .AllowAnyHeader()
                .AllowAnyMethod()));

            var app = builder.Build();
            App = app;

            app.UseDefaultFiles();
            app.UseStaticFiles();
            app.UseCors();

            // Reconnexion auto à la dernière TV connue (lue en base), tentée au
            // démarrage du serveur sans bloquer le lancement de l'API : si la TV est
            // éteinte ou injoignable, l'échec est simplement logué et l'utilisateur
            // retombe sur l'écran de connexion comme avant. La client_key étant déjà
            // enregistrée, la reconnexion ne redemande pas d'appairage sur la TV.
            _ = StartupTasks.AutoReconnectAsync(app);

            // Ne pas ouvrir le navigateur automatiquement si on est lancé par l'UI desktop
            if (!args.Contains("--no-browser"))
            {
                _ = StartupTasks.OpenBrowserAsync(effectivePort);
            }

            SessionEndpoints.Map(app);
            ControlEndpoints.Map(app);
            SettingsEndpoints.Map(app);
            AppIconEndpoints.Map(app);

            await app.RunAsync();
        }

        public static async Task StopAsync()
        {
            if (App != null)
                await App.StopAsync();
        }
    }
}
