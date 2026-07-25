using Microsoft.Data.Sqlite;

namespace WebOsTv.Web
{
    public record TvProfile(string Host, string? Alias, bool Secure);
    public record IconCacheEntry(byte[] Bytes, string ContentType, bool Failed = false);

    /// <summary>
    /// Petite base SQLite embarquée (fichier unique, aucun serveur) qui remplace
    /// l'ancien store JSON. Deux tables : les profils TV appairées (client_key
    /// par TV, plus plusieurs TV possibles) et le mapping clavier configurable.
    /// </summary>
    public class AppDatabase
    {
        private readonly string _connectionString;
        private readonly object _lock = new();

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
            using var pragma = conn.CreateCommand();
            pragma.CommandText = "PRAGMA foreign_keys = ON;";
            pragma.ExecuteNonQuery();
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
                        (" ", "PLAY"),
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
