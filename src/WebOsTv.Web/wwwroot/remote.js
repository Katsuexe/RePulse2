const statusEl = document.getElementById('status');
const keylogEl = document.getElementById('keylog');

function setStatus(text, cls) {
  statusEl.textContent = text;
  statusEl.className = 'status-badge' + (cls ? ' ' + cls : '');
}

// Garde d'accès : cette page ne sert à rien sans connexion active.
// Si on n'est pas connecté (page rechargée, session expirée, TV éteinte au
// démarrage du serveur...), on renvoie directement vers l'écran de connexion.
async function guardConnection() {
  try {
    const status = await getStatus();
    if (!status.connected) {
      window.location.href = 'index.html';
      return null;
    }
    setStatus(`Connecté à ${status.host}`, 'ok');
    return status;
  } catch {
    setStatus('Erreur de statut', 'err');
    return null;
  }
}

guardConnection();
// Revérifie périodiquement au cas où la TV se déconnecterait pendant l'usage.
setInterval(guardConnection, 8000);

document.getElementById('notifyBtn').addEventListener('click', async () => {
  const input = document.getElementById('notifyMsg');
  const msg = input.value.trim();
  if (!msg) return;
  try {
    await apiPost('/api/notify', { message: msg });
    input.value = '';
  } catch (err) {
    setStatus('Erreur notification', 'err');
  }
});

// Un seul envoi en vol par bouton, pour ne pas saturer le websocket si
// l'utilisateur reste appuyé (répétition automatique du clavier).
const inFlight = new Set();

async function sendButton(name, el) {
  if (inFlight.has(name)) return;
  inFlight.add(name);
  if (el) el.classList.add('pressed');
  try {
    await apiPost('/api/button', { name });
  } catch (err) {
    setStatus('Erreur commande', 'err');
  } finally {
    inFlight.delete(name);
    if (el) el.classList.remove('pressed');
  }
}

document.querySelectorAll('[data-btn]').forEach(btn => {
  btn.addEventListener('click', () => sendButton(btn.dataset.btn, btn));
});

// --- Clavier du PC = télécommande (mapping chargé depuis la base) ---
let keyMap = {};

async function loadKeyBindings() {
  try {
    keyMap = await apiGet('/api/keybindings');
  } catch {
    // Filet de sécurité si la base n'est pas joignable : mapping par défaut minimal.
    keyMap = {
      ArrowLeft: 'LEFT', ArrowRight: 'RIGHT', ArrowUp: 'UP', ArrowDown: 'DOWN',
      Enter: 'OK', Escape: 'BACK', Backspace: 'BACK'
    };
  }
}
loadKeyBindings();

window.addEventListener('keydown', (e) => {
  if (e.repeat) return;
  if (document.activeElement && ['INPUT', 'TEXTAREA'].includes(document.activeElement.tagName)) return;

  const name = keyMap[e.key];
  if (!name) return;

  e.preventDefault();
  keylogEl.textContent = `Touche : ${e.key} → ${name}`;
  const btnEl = document.querySelector(`[data-btn="${name}"]`);
  sendButton(name, btnEl);
});

// --- Bascule animée entre la vue Télécommande et la vue Apps (carrousel CSS) ---
const viewTrack = document.getElementById('viewTrack');
const tabRemote = document.getElementById('tabRemote');
const tabApps = document.getElementById('tabApps');
const appsStatusEl = document.getElementById('appsStatus');
const appsGridEl = document.getElementById('appsGrid');
const reloadIconsBtn = document.getElementById('reloadIconsBtn');

let appsLoaded = false;

function setActiveTab(target) {
  tabRemote.classList.toggle('active', target === 'remote');
  tabApps.classList.toggle('active', target === 'apps');
  viewTrack.classList.toggle('show-apps', target === 'apps');
}

tabRemote.addEventListener('click', () => setActiveTab('remote'));
tabApps.addEventListener('click', () => {
  setActiveTab('apps');
  // Chargement paresseux : seulement à la 1ère ouverture de l'onglet,
  // pour ne pas interroger la TV inutilement si l'utilisateur ne l'ouvre jamais.
  if (!appsLoaded) {
    loadApps();
  }
});

// L'icône brute de la TV est en https:// avec un certificat auto-signé que le
// navigateur refuse pour une <img> : on passe par notre proxy /api/app-icon,
// qui la met en cache côté serveur (SQLite) pour ne la télécharger qu'une
// fois. `bust` force un nouveau nom d'URL pour que le navigateur ne réutilise
// pas non plus sa propre cache HTTP après un rechargement demandé.
function iconProxyUrl(tvIconUrl, bust) {
  const params = new URLSearchParams({ url: tvIconUrl });
  if (bust) params.set('v', String(bust));
  return `/api/app-icon?${params.toString()}`;
}

// La TV refuse aujourd'hui de servir la quasi-totalité des icônes (firmwares
// récents qui verrouillent l'accès externe à /resources/) : sans ceci, toutes
// les tuiles retombent sur le même pictogramme générique, indiscernables les
// unes des autres. On génère donc une couleur + initiale stables par app.
function appFallbackColor(seed) {
  let hash = 0;
  for (let i = 0; i < seed.length; i++) {
    hash = (hash * 31 + seed.charCodeAt(i)) >>> 0;
  }
  const hue = hash % 360;
  return `hsl(${hue}, 45%, 32%)`;
}

function buildFallbackTile(name) {
  const fallback = document.createElement('div');
  fallback.className = 'app-icon-fallback';
  const label = (name || '?').trim();
  fallback.textContent = label ? [...label][0] : '?';
  fallback.style.background = appFallbackColor(label || 'app');
  return fallback;
}

async function loadApps(forceRefreshIcons = false) {
  appsStatusEl.textContent = 'Chargement des applications…';
  appsGridEl.innerHTML = '';

  if (forceRefreshIcons) {
    try { await apiPost('/api/app-icons/refresh'); } catch { /* pas bloquant */ }
  }
  const bust = forceRefreshIcons ? Date.now() : null;

  try {
    const apps = await apiGet('/api/apps');
    appsLoaded = true;

    if (apps.length === 0) {
      appsStatusEl.textContent = "Aucune application trouvée sur la TV.";
      return;
    }
    appsStatusEl.textContent = '';

    apps.forEach(app => {
      const tile = document.createElement('button');
      tile.type = 'button';
      tile.className = 'app-tile';

      if (app.icon) {
        const img = document.createElement('img');
        img.src = iconProxyUrl(app.icon, bust);
        img.alt = app.title;
        // Si l'icône ne charge pas (TV qui refuse de la servir, timeout...),
        // on retombe sur une pastille colorée avec l'initiale de l'app plutôt
        // qu'une image cassée ou un pictogramme générique identique pour tous.
        img.addEventListener('error', () => {
          img.replaceWith(buildFallbackTile(app.title || app.id));
        });
        tile.appendChild(img);
      } else {
        tile.appendChild(buildFallbackTile(app.title || app.id));
      }

      const label = document.createElement('span');
      label.textContent = app.title || app.id;
      tile.appendChild(label);

      tile.addEventListener('click', () => launchApp(app.id, tile));
      appsGridEl.appendChild(tile);
    });
  } catch (err) {
    appsLoaded = false;
    appsStatusEl.textContent = 'Erreur de chargement des applications : ' + err.message;
  }
}

reloadIconsBtn.addEventListener('click', () => {
  if (reloadIconsBtn.disabled) return;
  reloadIconsBtn.disabled = true;
  const original = reloadIconsBtn.textContent;
  reloadIconsBtn.textContent = '⏳...';
  loadApps(true).finally(() => {
    reloadIconsBtn.disabled = false;
    reloadIconsBtn.textContent = original;
  });
});

async function launchApp(appId, tileEl) {
  tileEl.classList.add('launching');
  try {
    await apiPost('/api/launch', { appId });
    // Retour automatique sur la télécommande : l'app vient de s'ouvrir sur la TV.
    setActiveTab('remote');
  } catch (err) {
    setStatus('Erreur de lancement', 'err');
  } finally {
    tileEl.classList.remove('launching');
  }
}
