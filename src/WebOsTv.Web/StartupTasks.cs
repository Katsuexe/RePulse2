namespace WebOsTv.Web
{
    /// <summary>
    /// Tâches de démarrage lancées en arrière-plan au lancement du serveur.
    /// </summary>
    internal static class StartupTasks
    {
        /// <summary>
        /// Tente de se reconnecter automatiquement à la dernière TV connue sans
        /// bloquer le démarrage de l'API. L'échec est simplement logué.
        /// </summary>
        internal static Task AutoReconnectAsync(WebApplication app)
            => Task.Run(async () =>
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

        /// <summary>
        /// Ouvre le navigateur par défaut sur l'interface web après un court délai
        /// pour laisser Kestrel démarrer et écouter avant que la page soit chargée.
        /// </summary>
        internal static Task OpenBrowserAsync(int port)
            => Task.Run(async () =>
            {
                // Courte attente pour laisser Kestrel démarrer et écouter avant d'ouvrir
                // le navigateur, sinon la page peut arriver trop tôt.
                await Task.Delay(800);
                try
                {
                    var url = port == 80 ? "http://localhost" : $"http://localhost:{port}";
                    Console.WriteLine($"[startup] Ouverture du navigateur sur {url}");
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = url,
                        UseShellExecute = true
                    });
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[startup] Impossible d'ouvrir le navigateur : {ex.Message}");
                }
            });
    }
}
