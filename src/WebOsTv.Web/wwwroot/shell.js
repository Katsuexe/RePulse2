// Squelette partagé des vues authentifiées : topbar mobile + tabbar
// (transformée en sidebar par CSS selon le type de pointeur détecté), statut TV, garde de session,
// pilotage du loader plein écran, synchronisation du thème avec la base.

const NAV_ITEMS = [
  { href: '#remote',   label: 'Télécommande', icon: iconRemote() },
  { href: '#apps',     label: 'Applications', icon: iconApps() },
  { href: '#settings', label: 'Paramètres',   icon: iconSettings() },
];

function iconRemote() {
  return '<span class="material-symbols-outlined">remote_gen</span>';
}
function iconApps() {
  return '<span class="material-symbols-outlined">apps</span>';
}
function iconSettings() {
  return '<span class="material-symbols-outlined">settings</span>';
}

function iconMenu() {
  return '<span class="material-symbols-outlined">menu</span>';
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

    const statusContainer = document.createElement('div');
    statusContainer.style.display = 'flex';
    statusContainer.style.alignItems = 'center';

    const reconnectBtn = document.createElement('button');
    reconnectBtn.id = 'reconnectBtn';
    reconnectBtn.className = 'ghost';
    reconnectBtn.title = 'Reconnecter';
    reconnectBtn.style.display = 'inline-flex';
    reconnectBtn.style.padding = '4px';
    reconnectBtn.style.marginRight = '4px';
    reconnectBtn.innerHTML = '<span class="material-symbols-outlined" style="font-size:18px;">refresh</span>';
    reconnectBtn.addEventListener('click', async () => {
      if (isReconnecting) return;
      isReconnecting = true;
      setStatus('Reconnexion...', '');
      try { await apiPost('/api/reconnect'); }
      catch { setStatus('Non connecté', 'err'); }
      isReconnecting = false;
    });

    const powerBtn = document.createElement('button');
    powerBtn.id = 'powerBtn';
    powerBtn.className = 'ghost';
    powerBtn.title = 'Éteindre la TV';
    powerBtn.style.display = 'inline-flex';
    powerBtn.style.padding = '4px';
    powerBtn.style.marginRight = '4px';
    powerBtn.innerHTML = '<span class="material-symbols-outlined" style="font-size:18px;">power_settings_new</span>';
    powerBtn.addEventListener('click', async () => {
      try { await apiPost('/api/power-off'); } catch {}
    });

    const status = document.createElement('span');
    status.id = 'status';
    status.className = 'status-badge';
    status.textContent = 'Connexion…';
    
    statusContainer.appendChild(powerBtn);
    statusContainer.appendChild(reconnectBtn);
    statusContainer.appendChild(status);

    top.appendChild(brand);
    top.appendChild(statusContainer);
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
    status2.style.display = 'flex';
    status2.style.alignItems = 'center';
    status2.style.flexWrap = 'wrap';
    status2.style.gap = '8px';
    
    const actionGroupDesk = document.createElement('div');
    actionGroupDesk.style.display = 'flex';
    actionGroupDesk.style.gap = '8px';

    const powerBtnDesk = document.createElement('button');
    powerBtnDesk.id = 'powerBtnDesk';
    powerBtnDesk.className = 'ghost';
    powerBtnDesk.title = 'Éteindre la TV';
    powerBtnDesk.style.display = 'inline-flex';
    powerBtnDesk.style.padding = '6px';
    powerBtnDesk.innerHTML = '<span class="material-symbols-outlined" style="font-size:18px;">power_settings_new</span>';
    powerBtnDesk.addEventListener('click', async () => {
      try { await apiPost('/api/power-off'); } catch {}
    });

    const reconnectBtnDesk = document.createElement('button');
    reconnectBtnDesk.id = 'reconnectBtnDesk';
    reconnectBtnDesk.className = 'ghost';
    reconnectBtnDesk.title = 'Reconnecter';
    reconnectBtnDesk.style.display = 'inline-flex';
    reconnectBtnDesk.style.padding = '6px';
    reconnectBtnDesk.innerHTML = '<span class="material-symbols-outlined" style="font-size:18px;">refresh</span>';
    reconnectBtnDesk.addEventListener('click', async () => {
      if (isReconnecting) return;
      isReconnecting = true;
      setStatus('Reconnexion...', '');
      try { await apiPost('/api/reconnect'); }
      catch { setStatus('Non connecté', 'err'); }
      isReconnecting = false;
    });

    const statusDesk = document.createElement('span');
    statusDesk.id = 'status-desktop';
    statusDesk.className = 'status-badge';
    statusDesk.textContent = 'Connexion…';
    statusDesk.style.flex = '1';

    actionGroupDesk.appendChild(powerBtnDesk);
    actionGroupDesk.appendChild(reconnectBtnDesk);
    
    status2.appendChild(actionGroupDesk);
    status2.appendChild(statusDesk);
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

  ['reconnectBtn', 'reconnectBtnDesk'].forEach(id => {
    const el = document.getElementById(id);
    if (el) el.style.display = 'inline-flex';
  });
}

let isReconnecting = false;
window.addEventListener('tv-status', async (e) => {
  const status = e.detail;
  window.__tvStatus = status;

  if (!status || !status.connected) {
    // Si on est déjà sur l'écran d'accueil, on ne redirige pas
    const isIndex = window.location.pathname.indexOf('index.html') !== -1 || window.location.pathname === '/';
    
    if (isReconnecting) return;
    isReconnecting = true;
    setStatus('Reconnexion...', '');
    
    try {
      await apiPost('/api/reconnect');
      // Si réussi, le serveur renverra un SSE avec connected=true.
    } catch {
      setStatus('Non connecté', 'err');
    }
    isReconnecting = false;
  } else {
    setStatus(status.host, 'ok');
    if (!guardDone) {
      guardDone = true;
      maybeHideLoader();
    }
  }
});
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
// Le loader (maybeHideLoader) sera débloqué par le premier event tv-status (qui arrive quasi instantanément).
// Un petit timeout de sécurité au cas où l'EventSource tarde :
setTimeout(() => { if (!guardDone) { guardDone = true; maybeHideLoader(); } }, 2000);
