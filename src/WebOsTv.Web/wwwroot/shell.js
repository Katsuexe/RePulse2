// Squelette partagé des vues authentifiées : topbar mobile + tabbar
// (transformée en sidebar par CSS ≥ 900px), statut TV, garde de session,
// pilotage du loader plein écran, synchronisation du thème avec la base.

const NAV_ITEMS = [
  { href: 'remote.html',   label: 'Télécommande', icon: iconRemote() },
  { href: 'apps.html',     label: 'Applications', icon: iconApps() },
  { href: 'media.html',    label: 'Média',        icon: iconMedia() },
  { href: 'settings.html', label: 'Paramètres',   icon: iconSettings() },
];

function iconRemote() {
  return '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-linecap="round" stroke-linejoin="round"><rect x="6" y="2" width="12" height="20" rx="3"/><circle cx="12" cy="8" r="1.4"/><path d="M9 14h6M9 17h3"/></svg>';
}
function iconApps() {
  return '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="3" width="7" height="7" rx="1.5"/><rect x="14" y="3" width="7" height="7" rx="1.5"/><rect x="3" y="14" width="7" height="7" rx="1.5"/><rect x="14" y="14" width="7" height="7" rx="1.5"/></svg>';
}
function iconMedia() {
  return '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-linecap="round" stroke-linejoin="round"><polygon points="6 4 20 12 6 20 6 4"/></svg>';
}
function iconSettings() {
  return '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="3"/><path d="M19.4 15a1.7 1.7 0 0 0 .3 1.9l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.7 1.7 0 0 0-1.9-.3 1.7 1.7 0 0 0-1 1.5V21a2 2 0 1 1-4 0v-.1a1.7 1.7 0 0 0-1.1-1.5 1.7 1.7 0 0 0-1.9.3l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1a1.7 1.7 0 0 0 .3-1.9 1.7 1.7 0 0 0-1.5-1H3a2 2 0 1 1 0-4h.1a1.7 1.7 0 0 0 1.5-1.1 1.7 1.7 0 0 0-.3-1.9l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1a1.7 1.7 0 0 0 1.9.3H9a1.7 1.7 0 0 0 1-1.5V3a2 2 0 1 1 4 0v.1a1.7 1.7 0 0 0 1 1.5 1.7 1.7 0 0 0 1.9-.3l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1a1.7 1.7 0 0 0-.3 1.9V9a1.7 1.7 0 0 0 1.5 1H21a2 2 0 1 1 0 4h-.1a1.7 1.7 0 0 0-1.5 1z"/></svg>';
}

function currentPage() {
  return window.location.pathname.split('/').pop() || 'remote.html';
}

function renderTopbar() {
  const page = currentPage();
  // Topbar mobile (masquée en desktop par CSS)
  const top = document.getElementById('shell-topbar');
  if (top) {
    top.innerHTML = '';
    const brand = document.createElement('div');
    brand.className = 'brand';
    brand.textContent = 'RePulse';
    const status = document.createElement('span');
    status.id = 'status';
    status.className = 'status-badge';
    status.textContent = 'Connexion…';
    top.appendChild(brand);
    top.appendChild(status);
  }
  // Tabbar (mobile) / Sidebar (desktop)
  const bar = document.getElementById('shell-tabbar');
  if (bar) {
    bar.innerHTML = '';
    // En-tête de sidebar (masqué en mobile par CSS)
    const brandDesk = document.createElement('div');
    brandDesk.className = 'brand-desktop';
    brandDesk.innerHTML = 'RePulse<small>Télécommande TV LG</small>';
    bar.appendChild(brandDesk);
    NAV_ITEMS.forEach(item => {
      const a = document.createElement('a');
      a.href = item.href;
      a.innerHTML = item.icon + '<span>' + item.label + '</span>';
      if (item.href === page) a.classList.add('active');
      bar.appendChild(a);
    });
    // Statut (visible en bas de sidebar sur desktop, masqué en mobile où c'est la topbar qui gère)
    const status2 = document.createElement('div');
    status2.className = 'sidebar-status';
    status2.innerHTML = '<span id="status-desktop" class="status-badge">Connexion…</span>';
    bar.appendChild(status2);
  }
}

function setStatus(text, cls) {
  ['status', 'status-desktop'].forEach(id => {
    const el = document.getElementById(id);
    if (!el) return;
    el.textContent = text;
    el.className = 'status-badge' + (cls ? ' ' + cls : '');
  });
}

async function guardConnection() {
  try {
    let status = await getStatus();
    if (!status.connected) {
      setStatus('Reconnexion...', '');
      try {
        await apiPost('/api/reconnect');
        status = await getStatus();
      } catch { /* aucune TV enregistrée : on renvoie vers l'écran de connexion */ }
    }
    if (!status.connected) {
      window.location.href = 'index.html';
      return null;
    }
    setStatus(status.host, 'ok');
    window.__tvStatus = status;
    return status;
  } catch {
    setStatus('Erreur', 'err');
    return null;
  }
}

// --- Synchronisation du thème avec la base (source de vérité) -----------
async function syncThemeFromServer() {
  try {
    const settings = await apiGet('/api/settings');
    if (settings && settings.theme) {
      const local = localStorage.getItem('webostv:theme') || 'dark';
      if (local !== settings.theme) {
        localStorage.setItem('webostv:theme', settings.theme);
        document.documentElement.setAttribute('data-theme', settings.theme);
      }
    }
  } catch { /* pas bloquant */ }
}

// --- Loader : masqué quand la vue signale __viewReady + garde répondue ----
let guardDone = false;
let viewReady = false;
function maybeHideLoader() {
  if (guardDone && viewReady && window.LovLoader) window.LovLoader.hide();
}
window.__viewReady = function () {
  viewReady = true;
  maybeHideLoader();
};
// Certaines vues (index.html) n'appellent pas __viewReady : filet à 1.2s.
setTimeout(() => { viewReady = true; maybeHideLoader(); }, 1200);

renderTopbar();
syncThemeFromServer();
guardConnection().finally(() => { guardDone = true; maybeHideLoader(); });
setInterval(guardConnection, 8000);
