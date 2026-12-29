# API JSON RePulse

Base : `http://<ip-du-serveur>:<port>`. Corps des requêtes en JSON ; champs définis dans `src/WebOsTv.Web/Requests.cs`. `GET /api/events` est un flux SSE d'état.

| Méthode | Route |
| --- | --- |
| GET | `/api/app-icon` |
| POST | `/api/app-icons/refresh` |
| POST | `/api/button` |
| POST | `/api/type` |
| POST | `/api/delete` |
| POST | `/api/volume` |
| POST | `/api/mute` |
| POST | `/api/notify` |
| POST | `/api/power-off` |
| POST | `/api/mouse/move` |
| POST | `/api/mouse/click` |
| POST | `/api/mouse/scroll` |
| GET | `/api/apps` |
| POST | `/api/launch` |
| GET | `/api/status` |
| GET | `/api/events` |
| POST | `/api/reconnect` |
| POST | `/api/connect` |
| POST | `/api/disconnect` |
| GET | `/api/tv-profiles` |
| GET | `/api/discover` |
| GET | `/api/settings` |
| POST | `/api/settings/mouse-sensitivity` |
| POST | `/api/settings/scroll-sensitivity` |
| POST | `/api/settings/scroll-invert` |
| POST | `/api/settings/theme` |
| POST | `/api/settings/ping-interval` |
| GET | `/api/keybindings` |
| POST | `/api/keybindings` |
| DELETE | `/api/keybindings/{key}` |
| GET | `/api/tv-actions` |
| GET | `/api/settings/port` |
| POST | `/api/settings/port` |
