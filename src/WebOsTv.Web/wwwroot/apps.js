// Vue Applications : grille des apps installées, avec proxy d'icônes côté serveur.

const appsStatusEl = document.getElementById('appsStatus');
const appsGridEl = document.getElementById('appsGrid');
const reloadIconsBtn = document.getElementById('reloadIconsBtn');
const appsFilterEl = document.getElementById('appsFilter');

function iconProxyUrl(tvIconUrl, bust) {
  const params = new URLSearchParams({ url: tvIconUrl });
  if (bust) params.set('v', String(bust));
  return `/api/app-icon?${params.toString()}`;
}

function appFallbackColor(seed) {
  let hash = 0;
  for (let i = 0; i < seed.length; i++) {
    hash = (hash * 31 + seed.charCodeAt(i)) >>> 0;
  }
  const hue = hash % 360;
  return `hsl(${hue}, 30%, 92%)`;
}

function buildFallbackTile(name) {
  const fallback = document.createElement('div');
  fallback.className = 'app-icon-fallback';
  const label = (name || '?').trim();
  fallback.textContent = label ? [...label][0] : '?';
  fallback.style.background = appFallbackColor(label || 'app');
  return fallback;
}

function applyFilter() {
  const q = (appsFilterEl?.value || '').trim().toLowerCase();
  const tiles = appsGridEl.querySelectorAll('.app-tile');
  let shown = 0;
  tiles.forEach(t => {
    const name = (t.dataset.name || '').toLowerCase();
    const match = !q || name.includes(q);
    t.style.display = match ? '' : 'none';
    if (match) shown++;
  });
  if (q) appsStatusEl.textContent = `${shown} résultat(s) pour « ${appsFilterEl.value} ».`;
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

    if (apps.length === 0) {
      appsStatusEl.textContent = "Aucune application trouvée sur la TV.";
      return;
    }
    appsStatusEl.textContent = `${apps.length} application(s) disponibles.`;

    apps.forEach(app => {
      const tile = document.createElement('button');
      tile.type = 'button';
      tile.className = 'app-tile';
      tile.dataset.name = (app.title || app.id || '');

      if (app.icon) {
        const img = document.createElement('img');
        img.src = iconProxyUrl(app.icon, bust);
        img.alt = app.title;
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

    if (appsFilterEl && appsFilterEl.value) applyFilter();
  } catch (err) {
    appsStatusEl.textContent = 'Erreur de chargement des applications : ' + err.message;
  }
}

reloadIconsBtn.addEventListener('click', () => {
  if (reloadIconsBtn.disabled) return;
  reloadIconsBtn.disabled = true;
  const original = reloadIconsBtn.textContent;
  reloadIconsBtn.textContent = '…';
  loadApps(true).finally(() => {
    reloadIconsBtn.disabled = false;
    reloadIconsBtn.textContent = original;
  });
});

if (appsFilterEl) appsFilterEl.addEventListener('input', applyFilter);

async function launchApp(appId, tileEl) {
  tileEl.classList.add('launching');
  try {
    await apiPost('/api/launch', { appId });
    window.location.href = 'remote.html';
  } catch {
    setStatus('Erreur de lancement', 'err');
    tileEl.classList.remove('launching');
  }
}

loadApps();
