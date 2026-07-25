// Squelette partagé par les vues authentifiées (remote / apps / media).

const NAV_ITEMS = [
  { href: 'remote.html', label: 'Télécommande' },
  { href: 'apps.html',   label: 'Applications' },
  { href: 'media.html',  label: 'Média' },
  { href: 'settings.html', label: 'Paramètres' },
];

function currentPage() {
  return window.location.pathname.split('/').pop() || 'remote.html';
}

function renderTopbar() {
  const mount = document.getElementById('topbar');
  if (!mount) return;
  const page = currentPage();

  const left = document.createElement('div');
  left.className = 'topbar-status';

  const status = document.createElement('span');
  status.id = 'status';
  status.className = 'status-badge';
  status.textContent = 'Connexion…';
  left.appendChild(status);

  const back = document.createElement('a');
  back.className = 'link-back';
  back.href = 'index.html';
  back.textContent = 'Changer';
  left.appendChild(back);

  const nav = document.createElement('nav');
  nav.className = 'nav-tabs';
  NAV_ITEMS.forEach(item => {
    const a = document.createElement('a');
    a.href = item.href;
    a.textContent = item.label;
    if (item.href === page) a.classList.add('active');
    nav.appendChild(a);
  });

  mount.appendChild(left);
  mount.appendChild(nav);
}

function setStatus(text, cls) {
  const el = document.getElementById('status');
  if (!el) return;
  el.textContent = text;
  el.className = 'status-badge' + (cls ? ' ' + cls : '');
}

async function guardConnection() {
  try {
    let status = await getStatus();
    if (!status.connected) {
      // Le serveur a peut-être redémarré, ou la TV s'est rallumée entre-temps :
      // on retente une reconnexion auto (base : dernière TV connue, client_key
      // déjà enregistrée) avant de renvoyer vers l'écran de connexion.
      setStatus('Reconnexion...', '');
      try {
        await apiPost('/api/reconnect');
        status = await getStatus();
      } catch { /* aucune TV enregistrée, ou injoignable : on retombe sur l'écran de connexion */ }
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

renderTopbar();
guardConnection();
setInterval(guardConnection, 8000);
