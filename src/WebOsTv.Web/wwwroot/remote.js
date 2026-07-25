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

async function loadApps() {
  appsStatusEl.textContent = 'Chargement des applications…';
  appsGridEl.innerHTML = '';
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
        img.src = app.icon;
        img.alt = app.title;
        // Si l'icône ne charge pas (URL invalide, réseau, format non supporté
        // par le navigateur), on retombe sur un pictogramme générique plutôt
        // que de laisser une image cassée.
        img.addEventListener('error', () => {
          const fallback = document.createElement('div');
          fallback.className = 'app-icon-fallback';
          fallback.textContent = '📺';
          img.replaceWith(fallback);
        });
        tile.appendChild(img);
      } else {
        const fallback = document.createElement('div');
        fallback.className = 'app-icon-fallback';
        fallback.textContent = '📺';
        tile.appendChild(fallback);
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
