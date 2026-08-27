using Microsoft.Data.Sqlite;
using System.Globalization;

namespace WebOsTv.Web
{
    public record TvProfile(string Host, string? Alias, bool Secure);
    public record IconCacheEntry(byte[] Bytes, string ContentType, bool Failed = false);

    // Un groupe d'actions TV (ex: "Directionnel" -> LEFT/RIGHT/UP/DOWN), tel que
    // présenté dans le sélecteur de la vue Paramètres > Touches. L'ordre des
    // groupes et des actions à l'intérieur reflète `sort_order` en base.
    public record TvActionGroup(string Group, List<string> Actions);

    /// <summary>
    /// Petite base SQLite embarquée (fichier unique, aucun serveur) qui remplace
    /// l'ancien store JSON. Tables : profils TV appairées (client_key par TV,
    /// plusieurs TV possibles), mapping clavier configurable, cache d'icônes,
    /// réglages applicatifs (clé/valeur) et dictionnaire des actions TV
    /// disponibles (utilisé par la vue Paramètres pour peupler le sélecteur
    /// d'action associée à une touche).
    /// </summary>
    public class AppDatabase
    {
        private readonly string _connectionString;
        private readonly object _lock = new();

        // --- Identifiants (clés) de la table `settings` -----------------------
        // Chaque constante documente le format de valeur attendu, stocké en
        // texte (culture invariante pour les nombres) car SQLite/cette table
        // n'a pas de typage par colonne. Utilisées à la fois côté serveur
        // (Program.cs) et exposées telles quelles au client via /api/settings,
        // pour n'avoir qu'un seul endroit où ces identifiants sont définis.

        // Valeur attendue : nombre à virgule (ex: "1", "1.5"), multiplicateur
        // appliqué au déplacement du pointeur souris (trackpad tactile ET
        // souris verrouillée/Pointer Lock) avant envoi à la TV. 1 = vitesse
        // "brute" telle que mesurée par le navigateur, sans amplification ni
        // atténuation.
        public const string SettingMouseSensitivity = "mouse_sensitivity";

        // Valeur attendue : nombre à virgule, multiplicateur appliqué au
        // défilement (molette/scroll) avant envoi à la TV. Par défaut à la
        // moitié de la sensibilité neutre (0.5), le défilement brut du
        // navigateur s'étant avéré 2x trop rapide sur la TV.
        public const string SettingScrollSensitivity = "scroll_sensitivity";

        // Valeur attendue : "0" ou "1". Si "1", inverse le sens du défilement
        // envoyé à la TV par rapport au sens physique de la molette/du geste.
        public const string SettingScrollInvert = "scroll_invert";

        // Valeur attendue : "dark", "light" ou "auto". Défaut = "dark" (le mode
        // sombre est appliqué par défaut au 1er lancement ; "auto" suit la
        // préférence système via prefers-color-scheme côté navigateur).
        public const string SettingTheme = "theme";
        public static readonly string[] AllowedThemes = new[] { "dark", "light", "auto" };

        public const string SettingPingInterval = "ping_interval";

        // Port d'écoute HTTP du serveur. Valeur attendue : entier entre 1 et 65535.
        // Pris en compte au prochain redémarrage (Kestrel ne peut pas changer de
        // port à chaud). Peut aussi être surchargé au démarrage par l'arg --port.
        public const string SettingHttpPort = "http_port";
        public const int DefaultHttpPort = 8080;
        public const int HttpPortMin = 1;
        public const int HttpPortMax = 65535;
        public static string NormalizeTheme(string? value)
        {
            if (value == null) return "dark";
            var v = value.Trim().ToLowerInvariant();
            return Array.IndexOf(AllowedThemes, v) >= 0 ? v : "dark";
        }


        // Bornes et pas communs aux deux sensibilités ci-dessus : utilisés à la
        // fois pour valider/arrondir côté serveur (défense en profondeur si la
        // valeur reçue du client a été modifiée/altérée) et renvoyés au client
        // via /api/settings pour configurer les curseurs sans dupliquer ces
        // constantes des deux côtés.
        public const double SensitivityMin = 0.1;
        public const double SensitivityMax = 3.0;
        public const double SensitivityStep = 0.1;

        // Arrondit une sensibilité brute au pas défini ci-dessus et la borne
        // entre SensitivityMin/Max. Utilisé pour toute écriture en base de ces
        // deux réglages, afin qu'une valeur ne puisse jamais y être stockée en
        // dehors de la plage valide ou hors-grille (ex: 1.87398908 -> 1.9).
        public static double ClampSensitivity(double value)
        {
            var stepped = Math.Round(value / SensitivityStep, MidpointRounding.AwayFromZero) * SensitivityStep;
            return Math.Clamp(Math.Round(stepped, 1), SensitivityMin, SensitivityMax);
        }

        public AppDatabase(string dataDir)
        {
            Directory.CreateDirectory(dataDir);
            var dbPath = Path.Combine(dataDir, "webostv.db");
            _connectionString = $"Data Source={dbPath}";
            Initialize();
        }

        private SqliteConnection Open()
        {
            var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using (var pragma = conn.CreateCommand())
            {
                pragma.CommandText = "PRAGMA foreign_keys = ON;";
                pragma.ExecuteNonQuery();
            }
            // Contournement pour les supports montés via FUSE (ex: carte SD/clé
            // NTFS montée avec ntfs-3g, comme en dev) : ces pilotes ne gèrent pas
            // correctement le verrouillage de fichiers (fcntl) dont SQLite a
            // besoin pour son journal de transaction sur disque. Résultat : SQLite
            // renvoie "attempt to write a readonly database" alors que les droits
            // du fichier sont corrects. Garder le journal en mémoire évite ce
            // verrouillage raté (léger compromis : moins de résilience en cas de
            // crash brutal du process pendant une écriture, acceptable ici vu la
            // nature des données — préférences locales, pas critiques).
            using (var pragmaJournal = conn.CreateCommand())
            {
                pragmaJournal.CommandText = "PRAGMA journal_mode = MEMORY;";
                pragmaJournal.ExecuteNonQuery();
            }
            return conn;
        }

        private void Initialize()
        {
            lock (_lock)
            {
                using var conn = Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    CREATE TABLE IF NOT EXISTS tv_profiles (
                        host        TEXT PRIMARY KEY,
                        alias       TEXT,
                        secure      INTEGER NOT NULL DEFAULT 0,
                        client_key  TEXT,
                        updated_at  TEXT NOT NULL DEFAULT (datetime('now'))
                    );

                    CREATE TABLE IF NOT EXISTS key_bindings (
                        key    TEXT PRIMARY KEY,
                        action TEXT NOT NULL
                    );

                    CREATE TABLE IF NOT EXISTS icon_cache (
                        url          TEXT PRIMARY KEY,
                        content_type TEXT NOT NULL,
                        bytes        BLOB NOT NULL,
                        failed       INTEGER NOT NULL DEFAULT 0,
                        cached_at    TEXT NOT NULL DEFAULT (datetime('now'))
                    );

                    CREATE TABLE IF NOT EXISTS settings (
                        key   TEXT PRIMARY KEY,
                        value TEXT NOT NULL
                    );

                    CREATE TABLE IF NOT EXISTS tv_actions (
                        id         TEXT PRIMARY KEY,
                        group_name TEXT NOT NULL,
                        sort_order INTEGER NOT NULL
                    );
                    """;
                cmd.ExecuteNonQuery();

                // Migration douce pour les bases créées avant l'ajout de la colonne
                // `failed` (cache négatif) : on l'ajoute si elle n'existe pas déjà.
                using var checkColumn = conn.CreateCommand();
                checkColumn.CommandText = "PRAGMA table_info(icon_cache);";
                using var columnReader = checkColumn.ExecuteReader();
                var hasFailedColumn = false;
                while (columnReader.Read())
                {
                    if (string.Equals(columnReader.GetString(1), "failed", StringComparison.OrdinalIgnoreCase))
                    {
                        hasFailedColumn = true;
                        break;
                    }
                }
                columnReader.Close();
                if (!hasFailedColumn)
                {
                    using var addColumn = conn.CreateCommand();
                    addColumn.CommandText = "ALTER TABLE icon_cache ADD COLUMN failed INTEGER NOT NULL DEFAULT 0;";
                    addColumn.ExecuteNonQuery();
                }

                // Mapping par défaut à la 1ère création, pour que /api/keybindings
                // ne soit jamais vide sur une base fraîche.
                using var seedCheck = conn.CreateCommand();
                seedCheck.CommandText = "SELECT COUNT(*) FROM key_bindings;";
                var count = (long)(seedCheck.ExecuteScalar() ?? 0L);
                if (count == 0)
                {
                    // Les lettres seules sont réservées à la saisie de texte quand le
                    // clavier virtuel de la TV est affiché (cf. remote.js) : tout
                    // raccourci lettre doit donc passer par un modificateur (Alt+lettre)
                    // pour ne jamais entrer en conflit avec la frappe de texte.
                    var defaults = new (string Key, string Action)[]
                    {
                        ("ArrowLeft", "LEFT"), ("ArrowRight", "RIGHT"),
                        ("ArrowUp", "UP"), ("ArrowDown", "DOWN"),
                        ("Enter", "OK"), ("Escape", "HOME"), ("Backspace", "BACK"),
                        ("Alt+h", "HOME"), ("Alt+m", "MUTE"),
                        ("+", "VOLUMEUP"), ("-", "VOLUMEDOWN"),
                        ("PageUp", "CHANNELUP"), ("PageDown", "CHANNELDOWN"),
                        (" ", "PLAYPAUSE"),
                    };
                    foreach (var (key, action) in defaults)
                    {
                        using var seed = conn.CreateCommand();
                        seed.CommandText = "INSERT INTO key_bindings (key, action) VALUES ($key, $action);";
                        seed.Parameters.AddWithValue("$key", key);
                        seed.Parameters.AddWithValue("$action", action);
                        seed.ExecuteNonQuery();
                    }
                }
                else
                {
                    // Migration douce pour les bases existantes créées avant ce
                    // changement de défaut : si Échap est toujours sur l'ancien
                    // réglage par défaut (BACK), on la bascule sur HOME. On ne
                    // touche pas si l'utilisateur l'a déjà réaffectée à autre
                    // chose entre-temps (BACK ou HOME custom, etc.) pour ne
                    // jamais écraser un choix explicite.
                    using var migrateEscape = conn.CreateCommand();
                    migrateEscape.CommandText = """
                        UPDATE key_bindings SET action = 'HOME'
                        WHERE key = 'Escape' AND action = 'BACK';
                        """;
                    migrateEscape.ExecuteNonQuery();

                    // Migration douce pour les bases existantes créées avant l'ajout du
                    // support Alt+lettre : les lettres seules sont désormais réservées à
                    // la saisie de texte (mode clavier virtuel côté TV), donc tout
                    // raccourci "lettre nue" (ex: "h") est renommé en "Alt+lettre" (ex:
                    // "Alt+h"). On ne touche pas si une combinaison Alt+lettre existe déjà
                    // pour cette lettre (choix explicite de l'utilisateur, on ne l'écrase
                    // pas et on laisse simplement l'ancien mapping "lettre nue" tel quel
                    // pour qu'il reste visible et modifiable depuis l'écran de config).
                    using var migrateLetters = conn.CreateCommand();
                    migrateLetters.CommandText = """
                        UPDATE key_bindings
                        SET key = 'Alt+' || LOWER(key)
                        WHERE LENGTH(key) = 1
                          AND key GLOB '[A-Za-z]'
                          AND NOT EXISTS (
                              SELECT 1 FROM key_bindings kb2
                              WHERE kb2.key = 'Alt+' || LOWER(key_bindings.key)
                          );
                        """;
                    migrateLetters.ExecuteNonQuery();
                }

                // Nettoyage : Suppression des anciens réglages de boutons rapides (abandonnés)
                using var cleanQuickBtns = conn.CreateCommand();
                cleanQuickBtns.CommandText = "DELETE FROM settings WHERE key LIKE 'quick_btn_%';";
                cleanQuickBtns.ExecuteNonQuery();

                // Migration douce : la touche Espace qui était mappée à PLAY par défaut passe à PLAYPAUSE
                using var migrateSpace = conn.CreateCommand();
                migrateSpace.CommandText = "UPDATE key_bindings SET action = 'PLAYPAUSE' WHERE key = ' ' AND action = 'PLAY';";
                migrateSpace.ExecuteNonQuery();

                // Réglages par défaut : on insère chaque clé indépendamment (et
                // seulement si absente) plutôt qu'en bloc sur base vide comme pour
                // key_bindings, pour que l'ajout d'un nouveau réglage dans une
                // future version vienne compléter une base existante sans jamais
                // écraser une valeur déjà choisie par l'utilisateur.
                var defaultSettings = new (string Key, string Value)[]
                {
                    (SettingMouseSensitivity, "1"),
                    (SettingScrollSensitivity, "0.5"),
                    (SettingScrollInvert, "0"),
                    (SettingTheme, "dark"),
                    (SettingHttpPort, DefaultHttpPort.ToString(CultureInfo.InvariantCulture)),
                    (SettingPingInterval, "5"),
                };
                foreach (var (key, value) in defaultSettings)
                {
                    using var seedSetting = conn.CreateCommand();
                    seedSetting.CommandText = "INSERT OR IGNORE INTO settings (key, value) VALUES ($key, $value);";
                    seedSetting.Parameters.AddWithValue("$key", key);
                    seedSetting.Parameters.AddWithValue("$value", value);
                    seedSetting.ExecuteNonQuery();
                }

                // Dictionnaire des actions TV disponibles (ex: LEFT, HOME, MUTE...),
                // utilisé par la vue Paramètres > Touches pour peupler le sélecteur
                // d'action à associer à une touche. Vivait auparavant en dur dans
                // wwwroot/keybindings.js (BUTTON_GROUPS) ; centralisé ici pour rester
                // la source unique de vérité, alignée sur le protocole SSAP webOS
                // (cf. Controls.cs / webOS-ssap-reference).
                using var actionsSeedCheck = conn.CreateCommand();
                actionsSeedCheck.CommandText = "SELECT COUNT(*) FROM tv_actions;";
                var actionsCount = (long)(actionsSeedCheck.ExecuteScalar() ?? 0L);
                if (actionsCount == 0)
                {
                    var actionGroups = new (string Group, string[] Actions)[]
                    {
                        ("Directionnel", new[] { "LEFT", "RIGHT", "UP", "DOWN" }),
                        ("Couleurs", new[] { "RED", "GREEN", "YELLOW", "BLUE" }),
                        ("Chaîne / Volume", new[] { "CHANNELUP", "CHANNELDOWN", "VOLUMEUP", "VOLUMEDOWN", "MUTE" }),
                        ("Lecture média", new[] { "PLAY", "PAUSE", "PLAYPAUSE", "STOP", "REWIND", "FASTFORWARD" }),
                        ("Navigation", new[] { "BACK", "EXIT", "ENTER", "HOME", "MENU", "QMENU" }),
                        ("Streaming", new[] { "AMAZON", "NETFLIX" }),
                        ("Affichage", new[] { "3D_MODE", "ASPECT_RATIO", "LIVE_ZOOM", "MAGNIFIER_ZOOM" }),
                        ("Accessibilité", new[] { "AD", "CC", "SAP" }),
                        ("TV en direct", new[] { "DASH", "GUIDE", "LIST", "PROGRAM" }),
                        ("Tableau de bord", new[] { "INPUT_HUB", "MYAPPS", "RECENT" }),
                        ("Divers", new[] { "POWER", "INFO", "RECORD", "SCREEN_REMOTE", "TELETEXT" }),
                        ("Numérique", new[] { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "ASTERISK" }),
                        ("Texte", new[] { "TEXTOPTION" }),
                    };
                    var order = 0;
                    foreach (var (group, actions) in actionGroups)
                    {
                        foreach (var action in actions)
                        {
                            using var seedAction = conn.CreateCommand();
                            seedAction.CommandText = """
                                INSERT INTO tv_actions (id, group_name, sort_order) VALUES ($id, $group, $order);
                                """;
                            seedAction.Parameters.AddWithValue("$id", action);
                            seedAction.Parameters.AddWithValue("$group", group);
                            seedAction.Parameters.AddWithValue("$order", order++);
                            seedAction.ExecuteNonQuery();
                        }
                    }
                }
            }
        }

        public string? GetClientKey(string host)
        {
            lock (_lock)
            {
                using var conn = Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT client_key FROM tv_profiles WHERE host = $host;";
                cmd.Parameters.AddWithValue("$host", host);
                var result = cmd.ExecuteScalar();
                return result is null or DBNull ? null : (string)result;
            }
        }

        public void SaveTvProfile(string host, bool secure, string? clientKey, string? alias = null)
        {
            lock (_lock)
            {
                using var conn = Open();
                using var cmd = conn.CreateCommand();
                // Upsert : conserve l'alias existant si non fourni, met à jour le reste.
                cmd.CommandText = """
                    INSERT INTO tv_profiles (host, alias, secure, client_key, updated_at)
                    VALUES ($host, $alias, $secure, $clientKey, datetime('now'))
                    ON CONFLICT(host) DO UPDATE SET
                        alias      = COALESCE($alias, tv_profiles.alias),
                        secure     = $secure,
                        client_key = COALESCE($clientKey, tv_profiles.client_key),
                        updated_at = datetime('now');
                    """;
                cmd.Parameters.AddWithValue("$host", host);
                cmd.Parameters.AddWithValue("$alias", (object?)alias ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$secure", secure ? 1 : 0);
                cmd.Parameters.AddWithValue("$clientKey", (object?)clientKey ?? DBNull.Value);
                cmd.ExecuteNonQuery();
            }
        }

        // Dernière TV utilisée (la plus récemment mise à jour) : c'est celle-ci
        // qu'on retente automatiquement au démarrage du serveur, ou quand le
        // front-end constate que la session n'est plus connectée.
        public TvProfile? GetLastTvProfile()
        {
            lock (_lock)
            {
                using var conn = Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT host, alias, secure FROM tv_profiles ORDER BY updated_at DESC LIMIT 1;";
                using var reader = cmd.ExecuteReader();
                if (!reader.Read()) return null;
                return new TvProfile(
                    reader.GetString(0),
                    reader.IsDBNull(1) ? null : reader.GetString(1),
                    reader.GetInt64(2) != 0
                );
            }
        }

        public List<TvProfile> ListTvProfiles()
        {
            lock (_lock)
            {
                using var conn = Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT host, alias, secure FROM tv_profiles ORDER BY updated_at DESC;";
                using var reader = cmd.ExecuteReader();
                var list = new List<TvProfile>();
                while (reader.Read())
                {
                    list.Add(new TvProfile(
                        reader.GetString(0),
                        reader.IsDBNull(1) ? null : reader.GetString(1),
                        reader.GetInt64(2) != 0
                    ));
                }
                return list;
            }
        }

        public Dictionary<string, string> GetKeyBindings()
        {
            lock (_lock)
            {
                using var conn = Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT key, action FROM key_bindings;";
                using var reader = cmd.ExecuteReader();
                var map = new Dictionary<string, string>();
                while (reader.Read())
                {
                    map[reader.GetString(0)] = reader.GetString(1);
                }
                return map;
            }
        }

        public void SetKeyBinding(string key, string action)
        {
            lock (_lock)
            {
                using var conn = Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    INSERT INTO key_bindings (key, action) VALUES ($key, $action)
                    ON CONFLICT(key) DO UPDATE SET action = $action;
                    """;
                cmd.Parameters.AddWithValue("$key", key);
                cmd.Parameters.AddWithValue("$action", action);
                cmd.ExecuteNonQuery();
            }
        }

        public void DeleteKeyBinding(string key)
        {
            lock (_lock)
            {
                using var conn = Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "DELETE FROM key_bindings WHERE key = $key;";
                cmd.Parameters.AddWithValue("$key", key);
                cmd.ExecuteNonQuery();
            }
        }

        // --- Réglages applicatifs (clé/valeur générique, cf. constantes Setting*
        // en tête de classe pour la liste des clés connues et le format attendu
        // de leur valeur). ---

        public string GetSetting(string key, string defaultValue)
        {
            lock (_lock)
            {
                using var conn = Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT value FROM settings WHERE key = $key;";
                cmd.Parameters.AddWithValue("$key", key);
                var result = cmd.ExecuteScalar();
                return result is null or DBNull ? defaultValue : (string)result;
            }
        }

        public double GetSettingDouble(string key, double defaultValue)
        {
            var raw = GetSetting(key, defaultValue.ToString(CultureInfo.InvariantCulture));
            return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                ? value
                : defaultValue;
        }

        public bool GetSettingBool(string key, bool defaultValue)
            => GetSetting(key, defaultValue ? "1" : "0") == "1";

        public void SetSetting(string key, string value)
        {
            lock (_lock)
            {
                using var conn = Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    INSERT INTO settings (key, value) VALUES ($key, $value)
                    ON CONFLICT(key) DO UPDATE SET value = $value;
                    """;
                cmd.Parameters.AddWithValue("$key", key);
                cmd.Parameters.AddWithValue("$value", value);
                cmd.ExecuteNonQuery();
            }
        }


        // Thème d'interface (sombre/clair/auto). Défaut "dark" côté serveur, aligné
        // avec le seed ci-dessus et le script inline en tête de chaque page côté client.
        public string GetTheme() => NormalizeTheme(GetSetting(SettingTheme, "dark"));

        public string SetTheme(string value)
        {
            var normalized = NormalizeTheme(value);
            SetSetting(SettingTheme, normalized);
            return normalized;
        }

        // Port HTTP. Retourne DefaultHttpPort si la valeur stockée est absente ou invalide.
        public int GetPort()
        {
            var raw = GetSetting(SettingHttpPort, DefaultHttpPort.ToString(CultureInfo.InvariantCulture));
            return int.TryParse(raw, out var port) && port >= HttpPortMin && port <= HttpPortMax
                ? port
                : DefaultHttpPort;
        }

        // Sauvegarde le port après validation. Lance une ArgumentOutOfRangeException si
        // la valeur est hors plage, pour que l'appelant puisse renvoyer 400 au client.
        public int SetPort(int port)
        {
            if (port < HttpPortMin || port > HttpPortMax)
                throw new ArgumentOutOfRangeException(nameof(port),
                    $"Le port doit être compris entre {HttpPortMin} et {HttpPortMax}.");
            SetSetting(SettingHttpPort, port.ToString(CultureInfo.InvariantCulture));
            return port;
        }

        // --- Dictionnaire des actions TV (cf. seed dans Initialize) : lu par la
        // vue Paramètres > Touches pour peupler le sélecteur d'action, groupé et
        // ordonné comme au moment du seed. ---

        public List<TvActionGroup> GetTvActions()
        {
            lock (_lock)
            {
                using var conn = Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT id, group_name FROM tv_actions ORDER BY sort_order;";
                using var reader = cmd.ExecuteReader();
                var groups = new List<TvActionGroup>();
                TvActionGroup? current = null;
                while (reader.Read())
                {
                    var id = reader.GetString(0);
                    var groupName = reader.GetString(1);
                    if (current == null || current.Group != groupName)
                    {
                        current = new TvActionGroup(groupName, new List<string>());
                        groups.Add(current);
                    }
                    current.Actions.Add(id);
                }
                return groups;
            }
        }

        // --- Cache des icônes d'apps (la TV les sert en https:// avec un certificat
        // auto-signé que le navigateur refuse ; on les proxy et cache ici pour ne
        // les télécharger qu'une seule fois, sauf rechargement explicite demandé). ---

        public IconCacheEntry? GetCachedIcon(string url)
        {
            lock (_lock)
            {
                using var conn = Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT content_type, bytes, failed FROM icon_cache WHERE url = $url;";
                cmd.Parameters.AddWithValue("$url", url);
                using var reader = cmd.ExecuteReader();
                if (!reader.Read()) return null;

                var contentType = reader.GetString(0);
                var bytes = (byte[])reader["bytes"];
                var failed = reader.GetInt64(2) != 0;
                return new IconCacheEntry(bytes, contentType, failed);
            }
        }

        public void SaveIconCache(string url, byte[] bytes, string contentType)
        {
            lock (_lock)
            {
                using var conn = Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    INSERT INTO icon_cache (url, content_type, bytes, failed, cached_at)
                    VALUES ($url, $contentType, $bytes, 0, datetime('now'))
                    ON CONFLICT(url) DO UPDATE SET
                        content_type = $contentType,
                        bytes        = $bytes,
                        failed       = 0,
                        cached_at    = datetime('now');
                    """;
                cmd.Parameters.AddWithValue("$url", url);
                cmd.Parameters.AddWithValue("$contentType", contentType);
                cmd.Parameters.AddWithValue("$bytes", bytes);
                cmd.ExecuteNonQuery();
            }
        }

        // Cache négatif : évite de retenter en boucle (à chaque ouverture de la
        // vue Apps) des icônes que la TV refuse systématiquement de servir
        // (ex: firmware récent qui verrouille l'accès externe à /resources/).
        // Vidé par /api/app-icons/refresh comme le reste du cache.
        public void SaveIconCacheFailure(string url)
        {
            lock (_lock)
            {
                using var conn = Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    INSERT INTO icon_cache (url, content_type, bytes, failed, cached_at)
                    VALUES ($url, '', X'', 1, datetime('now'))
                    ON CONFLICT(url) DO UPDATE SET
                        failed    = 1,
                        cached_at = datetime('now');
                    """;
                cmd.Parameters.AddWithValue("$url", url);
                cmd.ExecuteNonQuery();
            }
        }

        public void ClearIconCache()
        {
            lock (_lock)
            {
                using var conn = Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "DELETE FROM icon_cache;";
                cmd.ExecuteNonQuery();
            }
        }
    }
}
