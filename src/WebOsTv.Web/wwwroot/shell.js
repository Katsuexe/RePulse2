// Squelette partagé des vues authentifiées : topbar mobile + tabbar
// (transformée en sidebar par CSS selon le type de pointeur détecté), statut TV, garde de session,
// pilotage du loader plein écran, synchronisation du thème avec la base.

const NAV_ITEMS = [
  { href: '#remote',   label: 'Télécommande', icon: iconRemote() },
  { href: '#apps',     label: 'Applications', icon: iconApps() },
  { href: '#settings', label: 'Paramètres',   icon: iconSettings() },
];

function iconRemote() {
  return '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-linecap="round" stroke-linejoin="round"><rect x="6" y="2" width="12" height="20" rx="3"/><circle cx="12" cy="8" r="1.4"/><path d="M9 14h6M9 17h3"/></svg>';
}
function iconApps() {
  return '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="3" width="7" height="7" rx="1.5"/><rect x="14" y="3" width="7" height="7" rx="1.5"/><rect x="3" y="14" width="7" height="7" rx="1.5"/><rect x="14" y="14" width="7" height="7" rx="1.5"/></svg>';
}
function iconSettings() {
  return '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="3"/><path d="M19.4 15a1.7 1.7 0 0 0 .3 1.9l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.7 1.7 0 0 0-1.9-.3 1.7 1.7 0 0 0-1 1.5V21a2 2 0 1 1-4 0v-.1a1.7 1.7 0 0 0-1.1-1.5 1.7 1.7 0 0 0-1.9.3l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1a1.7 1.7 0 0 0 .3-1.9 1.7 1.7 0 0 0-1.5-1H3a2 2 0 1 1 0-4h.1a1.7 1.7 0 0 0 1.5-1.1 1.7 1.7 0 0 0-.3-1.9l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1a1.7 1.7 0 0 0 1.9.3H9a1.7 1.7 0 0 0 1-1.5V3a2 2 0 1 1 4 0v.1a1.7 1.7 0 0 0 1 1.5 1.7 1.7 0 0 0 1.9-.3l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1a1.7 1.7 0 0 0-.3 1.9V9a1.7 1.7 0 0 0 1.5 1H21a2 2 0 1 1 0 4h-.1a1.7 1.7 0 0 0-1.5 1z"/></svg>';
}

function iconMenu() {
  return '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M4 7h16M4 12h16M4 17h16"/></svg>';
}

function currentView() {
  const hash = window.location.hash || '#remote';
  return hash;
}

function switchView(hash) {
  const viewId = 'view-' + (hash === '#remote' ? 'remote.html' : hash === '#apps' ? 'apps.html' : 'settings.html');
  
  // Basculer l'affichage des mains
  document.querySelectorAll('main.app-main').forEach(main => {
    main.hidden = (main.id !== viewId);
  });
  
  // Mettre à jour les liens actifs
  document.querySelectorAll('#shell-tabbar a').forEach(a => {
    a.classList.toggle('active', a.getAttribute('href') === hash);
  });
}

// Écouter les changements de hash (bouton retour du navigateur)
window.addEventListener('hashchange', () => {
  switchView(currentView());
});

function renderTopbar() {
  const page = currentView();
  // Topbar mobile
  const top = document.getElementById('shell-topbar');
  if (top) {
    top.innerHTML = '';
    const navBtn = document.createElement('button');
    navBtn.type = 'button';
    navBtn.id = 'navToggleBtn';
    navBtn.className = 'nav-toggle-btn';
    navBtn.setAttribute('aria-label', 'Ouvrir le menu');
    navBtn.setAttribute('aria-expanded', 'false');
    navBtn.innerHTML = iconMenu();
    navBtn.addEventListener('click', () => setNavOpen(!document.querySelector('.app-shell')?.classList.contains('nav-open')));
    top.appendChild(navBtn);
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
  // Tabbar / Sidebar
  const bar = document.getElementById('shell-tabbar');
  if (bar) {
    bar.innerHTML = '';
    const brandDesk = document.createElement('div');
    brandDesk.className = 'brand-desktop';
    brandDesk.innerHTML = 'RePulse<small>Télécommande TV LG</small>';
    bar.appendChild(brandDesk);
    
    NAV_ITEMS.forEach(item => {
      const a = document.createElement('a');
      a.href = item.href;
      a.innerHTML = item.icon + '<span>' + item.label + '</span>';
      if (item.href === page) a.classList.add('active');
      a.addEventListener('click', () => {
        setNavOpen(false);
      });
      bar.appendChild(a);
    });
    
    const status2 = document.createElement('div');
    status2.className = 'sidebar-status';
    status2.innerHTML = '<span id="status-desktop" class="status-badge">Connexion…</span>';
    bar.appendChild(status2);
  }
  ensureNavBackdrop();
}

// --- Panneau de navigation rétractable (PC en fenêtre étroite) ----------
// La sidebar reste fixe en grand écran ; sous un certain seuil elle se
// range hors champ et s'ouvre en overlay par-dessus le contenu, flouté
// derrière elle, via le bouton menu de la topbar.
function ensureNavBackdrop() {
  if (document.getElementById('navBackdrop')) return;
  const backdrop = document.createElement('div');
  backdrop.id = 'navBackdrop';
  backdrop.className = 'nav-backdrop';
  backdrop.addEventListener('click', () => setNavOpen(false));
  document.body.appendChild(backdrop);
}
function setNavOpen(open) {
  const shell = document.querySelector('.app-shell');
  const btn = document.getElementById('navToggleBtn');
  if (!shell) return;
  shell.classList.toggle('nav-open', open);
  if (btn) btn.setAttribute('aria-expanded', String(open));
}
document.addEventListener('keydown', e => {
  if (e.key === 'Escape') setNavOpen(false);
});
const narrowDesktopMQ = window.matchMedia('(pointer: fine) and (hover: hover) and (max-width: 1100px)');
narrowDesktopMQ.addEventListener('change', e => { if (!e.matches) setNavOpen(false); });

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
switchView(currentView());
syncThemeFromServer();
guardConnection().finally(() => { guardDone = true; maybeHideLoader(); });
setInterval(guardConnection, 8000);
