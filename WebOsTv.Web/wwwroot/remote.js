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
      Enter: 'OK', Escape: 'HOME', Backspace: 'BACK'
    };
  }
}
loadKeyBindings();

window.addEventListener('keydown', (e) => {
  if (e.repeat) return;
  if (captureListening) return;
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
const tabKeys = document.getElementById('tabKeys');
const appsStatusEl = document.getElementById('appsStatus');
const appsGridEl = document.getElementById('appsGrid');
const reloadIconsBtn = document.getElementById('reloadIconsBtn');

const TABS = ['remote', 'apps', 'keys'];
const TAB_BUTTONS = { remote: tabRemote, apps: tabApps, keys: tabKeys };
let keysLoaded = false;
let appsLoaded = false;
let lastApps = [];

function setActiveTab(target) {
  const index = TABS.indexOf(target);
  TABS.forEach(t => TAB_BUTTONS[t].classList.toggle('active', t === target));
  viewTrack.style.transform = `translateX(-${index * (100 / TABS.length)}%)`;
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
tabKeys.addEventListener('click', () => {
  setActiveTab('keys');
  if (!keysLoaded) {
    keysLoaded = true;
    renderKeysTab();
  }
});

const appsSearchEl = document.getElementById('appsSearch');

function normalize(str) {
  // Insensible aux accents/majuscules, pour que "youtube" trouve "YouTube"
  // même tapé sans accent sur une app comme "Météo".
  return (str || '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase();
}

function applyAppsFilter() {
  const query = normalize(appsSearchEl.value.trim());
  const tiles = appsGridEl.querySelectorAll('.app-tile');
  let visibleCount = 0;
  tiles.forEach(tile => {
    const match = !query || normalize(tile.dataset.title).includes(query);
    tile.style.display = match ? '' : 'none';
    if (match) visibleCount++;
  });
  if (lastApps.length > 0) {
    appsStatusEl.textContent = visibleCount === 0 ? 'Aucune application ne correspond à la recherche.' : '';
  }
}

appsSearchEl.addEventListener('input', applyAppsFilter);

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
    lastApps = apps;

    if (apps.length === 0) {
      appsStatusEl.textContent = "Aucune application trouvée sur la TV.";
      return;
    }
    appsStatusEl.textContent = '';

    apps.forEach(app => {
      const tile = document.createElement('button');
      tile.type = 'button';
      tile.className = 'app-tile';
      tile.dataset.title = app.title || app.id;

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
    applyAppsFilter();
  } catch (err) {
    appsLoaded = false;
    lastApps = [];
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

// --- Onglet Touches : CRUD complet sur le mapping clavier ---------------

const ACTIONS = [
  ['UP', '▲ Haut'], ['DOWN', '▼ Bas'], ['LEFT', '◀ Gauche'], ['RIGHT', '▶ Droite'],
  ['OK', '⏺ OK / Entrée'], ['HOME', '🏠 Accueil'], ['BACK', '↩ Retour'], ['MENU', '☰ Menu'],
  ['PLAY', '▶ Lecture'], ['PAUSE', '⏸ Pause'], ['STOP', '⏹ Stop'],
  ['REWIND', '⏪ Rembobiner'], ['FASTFORWARD', '⏩ Avance rapide'],
  ['MUTE', '🔇 Muet'], ['VOLUMEUP', '🔊 Volume +'], ['VOLUMEDOWN', '🔉 Volume -'],
  ['CHANNELUP', '📺 Chaîne +'], ['CHANNELDOWN', '📺 Chaîne -'],
  ['RED', '🔴 Rouge'], ['GREEN', '🟢 Vert'], ['YELLOW', '🟡 Jaune'], ['BLUE', '🔵 Bleu'],
  ['INFO', 'ℹ️ Info'], ['EXIT', '⏻ Quitter'], ['CC', '💬 Sous-titres'],
  ...Array.from({ length: 10 }, (_, n) => [String(n), `🔢 Chiffre ${n}`]),
];

// Libellés statiques pour les touches non imprimables (mêmes partout, quelle
// que soit la disposition du clavier physique).
const STATIC_KEY_LABELS = {
  ArrowLeft: '◀', ArrowRight: '▶', ArrowUp: '▲', ArrowDown: '▼',
  Enter: '⏎ Entrée', Escape: 'Échap', Backspace: '⌫ Retour arrière',
  ' ': '␣ Espace', Tab: '⇥ Tab', Delete: 'Suppr', Home: 'Origine', End: 'Fin',
  PageUp: 'Page ↑', PageDown: 'Page ↓', CapsLock: 'Verr. Maj',
  ...Object.fromEntries(Array.from({ length: 12 }, (_, i) => [`F${i + 1}`, `F${i + 1}`])),
};

const newBindingActionEl = document.getElementById('newBindingAction');
ACTIONS.forEach(([value, label]) => {
  const opt = document.createElement('option');
  opt.value = value;
  opt.textContent = label;
  newBindingActionEl.appendChild(opt);
});

function actionLabel(action) {
  const found = ACTIONS.find(([value]) => value === action);
  return found ? found[1] : action;
}

// --- Détection de la disposition du clavier -------------------------------
// navigator.keyboard.getLayoutMap() (Chrome/Edge/Opera desktop uniquement,
// spec WICG "Keyboard Map" : https://github.com/WICG/keyboard-map) renvoie la
// disposition RÉELLE du clavier connecté (code physique -> caractère produit),
// détectée à l'avance, sans attendre que l'utilisateur appuie sur une touche.
// On l'utilise pour retrouver, pour une touche déjà mappée (ex: "+"), sa
// position physique exacte (rangée du haut vs pavé numérique, etc.) plutôt
// que d'afficher un caractère brut ambigu. Absent sur Firefox/Safari : dans
// ce cas on retombe simplement sur le caractère stocké, toujours correct
// mais sans l'indice de position.
let layoutCharToCode = null; // Map<char, code> une fois détectée, sinon null.

async function detectKeyboardLayout() {
  const hintEl = document.getElementById('layoutHint');
  if (!navigator.keyboard || !navigator.keyboard.getLayoutMap) {
    hintEl.textContent = "(disposition non détectable sur ce navigateur — Chrome/Edge uniquement)";
    return;
  }
  try {
    const map = await navigator.keyboard.getLayoutMap();
    layoutCharToCode = new Map();
    for (const [code, char] of map.entries()) {
      if (!layoutCharToCode.has(char)) layoutCharToCode.set(char, code);
    }
    hintEl.textContent = `(disposition clavier détectée automatiquement — ${layoutCharToCode.size} touches reconnues)`;
  } catch {
    hintEl.textContent = "(détection de la disposition impossible — autorisation refusée)";
  }
}

function codePositionHint(code) {
  if (!code) return null;
  if (code.startsWith('Numpad')) return 'pavé numérique';
  if (code.startsWith('Digit')) return 'rangée du haut';
  if (code === 'Space') return null; // déjà explicite dans le libellé
  return null;
}

// Construit le libellé affiché pour une touche stockée (ex: "+" -> "+" avec
// sous-texte "pavé numérique" si la disposition détectée permet de savoir
// que ce caractère vient du pavé numérique plutôt que de la rangée du haut).
function describeKey(key) {
  if (key in STATIC_KEY_LABELS) {
    return { label: STATIC_KEY_LABELS[key], sub: null };
  }
  const code = layoutCharToCode ? layoutCharToCode.get(key) : null;
  return { label: key, sub: codePositionHint(code) };
}

function renderKeyChip(key) {
  const { label, sub } = describeKey(key);
  const chip = document.createElement('span');
  chip.className = 'key-chip';
  chip.textContent = label;
  if (sub) {
    const small = document.createElement('small');
    small.textContent = sub;
    chip.appendChild(small);
  }
  return chip;
}

// --- Capture d'une touche physique -----------------------------------------
// Réutilisé à la fois pour "Ajouter" une nouvelle touche et pour "Réaffecter"
// une touche existante : on écoute le prochain keydown valide (pas un
// modificateur seul, pas une répétition) puis on rend la main à `onCaptured`.
let captureListening = false;

function startCapture(onCaptured, statusEl) {
  if (captureListening) return;
  captureListening = true;
  const modifiersOnly = new Set(['Shift', 'Control', 'Alt', 'Meta', 'CapsLock']);

  function handler(e) {
    if (e.repeat || modifiersOnly.has(e.key)) return;
    e.preventDefault();
    e.stopPropagation();
    window.removeEventListener('keydown', handler, true);
    captureListening = false;
    onCaptured(e.key, e.code);
  }

  if (statusEl) statusEl.textContent = 'Appuie sur une touche du clavier…';
  window.addEventListener('keydown', handler, true);
}

// --- Rendu du tableau + formulaire d'ajout ---------------------------------

async function renderKeysTab() {
  await detectKeyboardLayout();
  await refreshKeysTable();
}

async function refreshKeysTable() {
  const tbody = document.getElementById('keysTableBody');
  tbody.innerHTML = '';
  let bindings;
  try {
    bindings = await apiGet('/api/keybindings');
  } catch {
    tbody.innerHTML = '<tr><td colspan="3">Erreur de chargement du mapping.</td></tr>';
    return;
  }

  Object.entries(bindings).forEach(([key, action]) => {
    const tr = document.createElement('tr');

    const tdKey = document.createElement('td');
    tdKey.appendChild(renderKeyChip(key));
    tr.appendChild(tdKey);

    const tdAction = document.createElement('td');
    const select = document.createElement('select');
    ACTIONS.forEach(([value, label]) => {
      const opt = document.createElement('option');
      opt.value = value;
      opt.textContent = label;
      if (value === action) opt.selected = true;
      select.appendChild(opt);
    });
    select.addEventListener('change', async () => {
      try {
        await apiPost('/api/keybindings', { key, action: select.value });
      } catch {
        setStatus('Erreur de sauvegarde', 'err');
      }
    });
    tdAction.appendChild(select);
    tr.appendChild(tdAction);

    const tdActions = document.createElement('td');
    tdActions.className = 'actions-cell';

    const rebindBtn = document.createElement('button');
    rebindBtn.type = 'button';
    rebindBtn.textContent = '🔁';
    rebindBtn.title = 'Réaffecter à une autre touche';
    rebindBtn.addEventListener('click', () => {
      rebindBtn.disabled = true;
      rebindBtn.textContent = '⌛';
      startCapture(async (newKey) => {
        rebindBtn.disabled = false;
        rebindBtn.textContent = '🔁';
        if (newKey === key) return;
        try {
          await apiPost('/api/keybindings', { key: newKey, action });
          await apiDelete(`/api/keybindings/${encodeURIComponent(key)}`);
          await refreshKeysTable();
        } catch {
          setStatus('Erreur de réaffectation', 'err');
        }
      });
    });
    tdActions.appendChild(rebindBtn);

    const deleteBtn = document.createElement('button');
    deleteBtn.type = 'button';
    deleteBtn.textContent = '🗑️';
    deleteBtn.title = 'Supprimer ce mapping';
    deleteBtn.addEventListener('click', async () => {
      try {
        await apiDelete(`/api/keybindings/${encodeURIComponent(key)}`);
        await refreshKeysTable();
      } catch {
        setStatus('Erreur de suppression', 'err');
      }
    });
    tdActions.appendChild(deleteBtn);

    tr.appendChild(tdActions);
    tbody.appendChild(tr);
  });
}

// --- Formulaire d'ajout d'une nouvelle touche ------------------------------

let pendingCapturedKey = null;
const captureKeyBtn = document.getElementById('captureKeyBtn');
const addBindingBtn = document.getElementById('addBindingBtn');
const captureStatusEl = document.getElementById('captureStatus');

function updateAddButtonState() {
  addBindingBtn.disabled = !pendingCapturedKey;
}

captureKeyBtn.addEventListener('click', () => {
  captureKeyBtn.classList.add('listening');
  captureKeyBtn.textContent = '⏳ Appuie sur une touche…';
  startCapture((key) => {
    pendingCapturedKey = key;
    captureKeyBtn.classList.remove('listening');
    const { label } = describeKey(key);
    captureKeyBtn.textContent = `➕ ${label}`;
    captureStatusEl.textContent = 'Touche capturée. Choisis une commande puis clique sur Ajouter.';
    updateAddButtonState();
  }, captureStatusEl);
});

addBindingBtn.addEventListener('click', async () => {
  if (!pendingCapturedKey) return;
  try {
    await apiPost('/api/keybindings', { key: pendingCapturedKey, action: newBindingActionEl.value });
    captureStatusEl.textContent = 'Touche ajoutée.';
    pendingCapturedKey = null;
    captureKeyBtn.textContent = '➕ Capturer une touche';
    updateAddButtonState();
    await refreshKeysTable();
    // Le nouveau mapping s'applique immédiatement au clavier PC en cours d'usage.
    await loadKeyBindings();
  } catch {
    setStatus("Erreur d'ajout", 'err');
  }
});
