// Vue Télécommande : D-pad, Accueil/Retour/Menu, Volume/Chaîne, raccourcis clavier.
// Le statut de connexion, la nav et la garde de session sont gérés dans shell.js.

const keylogEl = document.getElementById('keylog');
const shortcutsBody = document.getElementById('shortcutsBody');
const shortcutsToggle = document.getElementById('shortcutsToggle');

// Toggle du panneau raccourcis
shortcutsToggle?.addEventListener('click', () => {
  const open = shortcutsBody.hidden;
  shortcutsBody.hidden = !open;
  shortcutsToggle.setAttribute('aria-expanded', open ? 'true' : 'false');
});

const remoteModeToggle = document.getElementById('remoteModeToggle');
const dpadModeEl = document.getElementById('dpadMode');
const mouseModeEl = document.getElementById('mouseMode');
const mediaModeEl = document.getElementById('mediaMode');
const tvModeEl = document.getElementById('tvMode');

function setRemoteMode(mode) {
  if (!remoteModeToggle || !dpadModeEl || !mouseModeEl || !mediaModeEl || !tvModeEl) return;
  dpadModeEl.hidden = mode !== 'dpad';
  mouseModeEl.hidden = mode !== 'mouse';
  mediaModeEl.hidden = mode !== 'media';
  tvModeEl.hidden = mode !== 'tv';
  remoteModeToggle.querySelectorAll('button').forEach(b => {
    b.classList.toggle('active', b.dataset.mode === mode);
  });
  // En quittant le mode souris, on relâche le Pointer Lock s'il était actif.
  if (mode !== 'mouse' && typeof mouseCaptureActive !== 'undefined' && mouseCaptureActive) {
    document.exitPointerLock?.();
  }
}
remoteModeToggle?.addEventListener('click', (e) => {
  const btn = e.target.closest('button[data-mode]');
  if (!btn) return;
  setRemoteMode(btn.dataset.mode);
});

let nextIsPlay = false;
const inFlight = new Set();
async function sendButton(name, el) {
  if (name === 'PLAYPAUSE') {
    name = nextIsPlay ? 'PLAY' : 'PAUSE';
    nextIsPlay = !nextIsPlay;
  }
  if (inFlight.has(name)) return;
  inFlight.add(name);
  if (el) el.classList.add('pressed');
  try {
    await apiPost('/api/button', { name });
  } catch {
    setStatus('Erreur commande', 'err');
  } finally {
    inFlight.delete(name);
    if (el) el.classList.remove('pressed');
  }
}

document.querySelectorAll('[data-btn]').forEach(btn => {
  btn.addEventListener('click', () => {
    sendButton(btn.dataset.btn, btn);
  });
});

// --- Clavier PC = télécommande (mapping chargé depuis la base) ---
let keyMap = {};
window.loadKeyBindings = async function loadKeyBindings() {
  try {
    keyMap = await apiGet('/api/keybindings');
  } catch {
    keyMap = {
      ArrowLeft: 'LEFT', ArrowRight: 'RIGHT', ArrowUp: 'UP', ArrowDown: 'DOWN',
      Enter: 'OK', Escape: 'HOME', Backspace: 'BACK'
    };
  }
  renderShortcuts();
}

// --- Carte "Raccourcis clavier" : rendu clair, groupé par catégorie -------
const ACTION_GROUPS = {
  'Navigation': ['UP', 'DOWN', 'LEFT', 'RIGHT', 'OK', 'HOME', 'BACK', 'MENU'],
  'Volume / Chaîne': ['VOLUMEUP', 'VOLUMEDOWN', 'MUTE', 'CHANNELUP', 'CHANNELDOWN'],
  'Lecture média': ['PLAY', 'PAUSE', 'STOP', 'REWIND', 'FASTFORWARD'],
};
const ACTION_LABEL = {
  UP: 'Haut', DOWN: 'Bas', LEFT: 'Gauche', RIGHT: 'Droite',
  OK: 'Valider', HOME: 'Accueil', BACK: 'Retour', MENU: 'Menu',
  VOLUMEUP: 'Volume +', VOLUMEDOWN: 'Volume −', MUTE: 'Muet',
  CHANNELUP: 'Chaîne +', CHANNELDOWN: 'Chaîne −',
  PLAY: 'Lecture', PAUSE: 'Pause', STOP: 'Stop',
  REWIND: 'Recul rapide', FASTFORWARD: 'Avance rapide',
};

function keyToKbdHtml(combo) {
  const parts = combo.split('+');
  return parts.map((p, i) => {
    const label = i === parts.length - 1
      ? (p.length === 1 ? p.toUpperCase() : (p === ' ' ? 'Espace' : p
          .replace('ArrowLeft', '←').replace('ArrowRight', '→')
          .replace('ArrowUp', '↑').replace('ArrowDown', '↓')
          .replace('Enter', 'Entrée').replace('Escape', 'Échap')
          .replace('Backspace', '⌫').replace('Delete', 'Suppr')
          .replace('PageUp', 'Pg↑').replace('PageDown', 'Pg↓')))
      : (p === 'Shift' ? 'Maj' : p);
    return '<kbd>' + label + '</kbd>';
  }).join('<span class="plus">+</span>');
}

// Icônes par groupe
const ACTION_GROUP_ICONS = {
  'Navigation':       'gamepad',
  'Volume / Chaîne':  'volume_up',
  'Lecture média':    'play_circle',
  'Saisie & souris':  'mouse',
};

function renderShortcuts() {
  if (!shortcutsBody) return;
  // Inverse le keyMap (action -> [combos])
  const byAction = {};
  Object.entries(keyMap).forEach(([combo, action]) => {
    (byAction[action] = byAction[action] || []).push(combo);
  });

  const html = [];
  const allGroups = {
    ...ACTION_GROUPS,
    'Saisie & souris': ['__clipboard__', '__mouse__', '__escape__', '__digits__'],
  };

  const systemRows = [
    { key: '__clipboard__', kbd: keyToKbdHtml('Ctrl+v'),         label: 'Coller dans le champ TV' },
    { key: '__mouse__',     kbd: keyToKbdHtml('Ctrl+Shift+m'),   label: 'Activer / désactiver la souris' },
    { key: '__escape__',    kbd: keyToKbdHtml('Escape'),         label: 'Quitter le Pointer Lock' },
    { key: '__digits__',    kbd: `${keyToKbdHtml('0')}<span class="plus">…</span>${keyToKbdHtml('9')}`, label: 'Envoyer un chiffre à la TV' },
  ];

  Object.entries(allGroups).forEach(([groupName, actions]) => {
    let rows = '';
    if (groupName === 'Saisie & souris') {
      rows = systemRows.map(({ kbd, label }) =>
        `<div class="shortcut-row"><span class="keys">${kbd}</span><span class="action">${label}</span></div>`
      ).join('');
    } else {
      rows = actions
        .filter(a => byAction[a] && byAction[a].length)
        .map(a => {
          const keys = byAction[a].map(keyToKbdHtml).join(' <span class="plus">ou</span> ');
          return `<div class="shortcut-row"><span class="keys">${keys}</span><span class="action">${ACTION_LABEL[a] || a}</span></div>`;
        }).join('');
    }
    if (!rows) return;
    const icon = ACTION_GROUP_ICONS[groupName] || 'keyboard';
    html.push(`
      <div class="shortcut-group">
        <div class="shortcut-group-head">
          <span class="material-symbols-outlined shortcut-group-icon">${icon}</span>
          <h3>${groupName}</h3>
        </div>
        <div class="shortcuts-grid">${rows}</div>
      </div>`);
  });

  shortcutsBody.innerHTML = html.join('');
}


const mobileKeyboardBanner = document.getElementById('mobileKeyboardBanner');
const mobileKeyboardInput = document.getElementById('mobileKeyboardInput');

// --- Mode saisie sur la TV : clavier virtuel affiché côté TV --------------
let keyboardVisible = false;
window.addEventListener('tv-status', (e) => {
  const status = e.detail;
  if (!status || !status.connected) return;
  
  const isVisible = !!status.keyboardVisible;
  if (isVisible !== keyboardVisible) {
    keyboardVisible = isVisible;
    if (mobileKeyboardBanner) {
      mobileKeyboardBanner.style.display = isVisible ? 'block' : 'none';
      if (isVisible) {
        mobileKeyboardInput.value = '';
        mobileKeyboardInput._lastVal = '';
      } else {
        mobileKeyboardInput.blur();
      }
    }
  }
});

async function typeText(text) { await apiPost('/api/type', { text }); }
async function deleteText(count = 1) { await apiPost('/api/delete', { count }); }

if (mobileKeyboardInput) {
  mobileKeyboardInput.addEventListener('input', (e) => {
    const val = mobileKeyboardInput.value || '';
    const lastVal = mobileKeyboardInput._lastVal || '';
    if (val.length > lastVal.length) {
      const added = val.slice(lastVal.length);
      typeText(added).catch(() => setStatus('Erreur de saisie', 'err'));
    } else if (val.length < lastVal.length) {
      const diff = lastVal.length - val.length;
      deleteText(diff).catch(() => setStatus('Erreur de saisie', 'err'));
    }
    mobileKeyboardInput._lastVal = val;
  });
  mobileKeyboardInput.addEventListener('keydown', (e) => {
    if (e.key === 'Enter') {
      sendButton('ENTER', null);
      mobileKeyboardInput.blur();
    }
  });
}

// --- Réglages souris ------------------------------------------------------
let mouseSettings = { mouseSensitivity: 1, scrollSensitivity: 0.5, scrollInvert: false };
async function loadMouseSettings() {
  try { mouseSettings = await apiGet('/api/settings'); } catch { /* défauts */ }
}

// --- Contrôle souris via Pointer Lock -------------------------------------
const mouseToggleBtn = document.getElementById('mouseToggleBtn');
let mouseCaptureActive = false;

function setMouseCaptureUi(active) {
  mouseCaptureActive = active;
  if (!mouseToggleBtn) return;
  mouseToggleBtn.classList.toggle('active', active);
  mouseToggleBtn.innerHTML = active 
    ? '<span class="material-symbols-outlined" style="vertical-align: middle; margin-right: 6px;">mouse</span> Souris activée (Échap)' 
    : '<span class="material-symbols-outlined" style="vertical-align: middle; margin-right: 6px;">mouse</span> Activer la souris';
}

function toggleMouseCapture() {
  if (mouseCaptureActive) { document.exitPointerLock?.(); return; }
  if (!document.body.requestPointerLock) {
    keylogEl.textContent = "Verrouillage souris non supporté ici : utilisez le pavé tactile.";
    return;
  }
  const result = document.body.requestPointerLock();
  if (result && typeof result.catch === 'function') {
    result.catch((err) => {
      keylogEl.textContent = `Verrouillage souris refusé (${err?.name || 'erreur'}) : utilisez le pavé tactile.`;
    });
  }
}

document.addEventListener('pointerlockchange', () => {
  setMouseCaptureUi(document.pointerLockElement === document.body);
});
document.addEventListener('pointerlockerror', () => {
  keylogEl.textContent = "Verrouillage souris refusé par le navigateur : utilisez le pavé tactile.";
});
mouseToggleBtn?.addEventListener('click', toggleMouseCapture);

// --- Envoi mouvement souris (throttled par requestAnimationFrame) ---------
let pendingDx = 0, pendingDy = 0, moveScheduled = false;
function flushMouseMove() {
  moveScheduled = false;
  if (pendingDx === 0 && pendingDy === 0) return;
  const dx = Math.round(pendingDx);
  const dy = Math.round(pendingDy);
  pendingDx -= dx; pendingDy -= dy;
  if (dx === 0 && dy === 0) return;
  apiPost('/api/mouse/move', { dx, dy }).catch(() => {});
}

document.addEventListener('mousemove', (e) => {
  if (!mouseCaptureActive) return;
  pendingDx += (e.movementX || 0) * mouseSettings.mouseSensitivity;
  pendingDy += (e.movementY || 0) * mouseSettings.mouseSensitivity;
  if (!moveScheduled) { moveScheduled = true; requestAnimationFrame(flushMouseMove); }
});
document.addEventListener('mousedown', (e) => {
  if (!mouseCaptureActive) return;
  e.preventDefault();
  apiPost('/api/mouse/click').catch(() => setStatus('Erreur souris', 'err'));
});

// --- Défilement centralisé (molette + trackpad + geste 2 doigts) ----------
let pendingScrollDx = 0, pendingScrollDy = 0, scrollScheduled = false;
const SCROLL_FLUSH_INTERVAL_MS = 40;
function flushMouseScroll() {
  scrollScheduled = false;
  if (pendingScrollDx === 0 && pendingScrollDy === 0) return;
  const dx = Math.round(pendingScrollDx);
  const dy = Math.round(pendingScrollDy);
  pendingScrollDx -= dx; pendingScrollDy -= dy;
  if (dx === 0 && dy === 0) return;
  apiPost('/api/mouse/scroll', { dx, dy }).catch(() => {});
}
function pushScrollDelta(rawDx, rawDy) {
  const invert = mouseSettings.scrollInvert ? -1 : 1;
  pendingScrollDx += rawDx * mouseSettings.scrollSensitivity * invert;
  pendingScrollDy += rawDy * mouseSettings.scrollSensitivity * invert;
  if (!scrollScheduled) { scrollScheduled = true; setTimeout(flushMouseScroll, SCROLL_FLUSH_INTERVAL_MS); }
}

// FIX UX : on ne capture PLUS le scroll de la page en permanence. Seulement si :
//   1) la souris est verrouillée (mode Pointer Lock actif), OU
//   2) l'événement se produit AU-DESSUS du pavé tactile (#mouseSurface).
// Dans tous les autres cas, le scroll de la page fonctionne normalement.
const mouseSurfaceEl = document.getElementById('mouseSurface');
document.addEventListener('wheel', (e) => {
  const overSurface = mouseSurfaceEl && (e.target === mouseSurfaceEl || mouseSurfaceEl.contains(e.target));
  if (!mouseCaptureActive && !overSurface) return; // pas de preventDefault → scroll normal
  e.preventDefault();
  pushScrollDelta(e.deltaX, e.deltaY);
}, { passive: false });

// --- Pavé tactile (souris + doigt) ---------------------------------------
if (mouseSurfaceEl) {
  let dragging = false;
  let startX = 0, startY = 0;
  let moved = false;
  const TAP_MOVE_THRESHOLD = 8;
  const activePointers = new Map();

  mouseSurfaceEl.addEventListener('pointerdown', (e) => {
    activePointers.set(e.pointerId, { x: e.clientX, y: e.clientY });
    mouseSurfaceEl.setPointerCapture(e.pointerId);
    mouseSurfaceEl.classList.add('active');
    e.preventDefault();
    if (activePointers.size === 1) {
      dragging = true; moved = false;
      startX = e.clientX; startY = e.clientY;
    } else {
      dragging = false;
    }
  });

  mouseSurfaceEl.addEventListener('pointermove', (e) => {
    const prev = activePointers.get(e.pointerId);
    if (!prev) return;
    const dx = e.clientX - prev.x;
    const dy = e.clientY - prev.y;
    activePointers.set(e.pointerId, { x: e.clientX, y: e.clientY });
    e.preventDefault();

    if (activePointers.size >= 2) { pushScrollDelta(-dx, -dy); return; }
    if (!dragging) return;
    if (Math.abs(e.clientX - startX) > TAP_MOVE_THRESHOLD || Math.abs(e.clientY - startY) > TAP_MOVE_THRESHOLD) moved = true;
    if (dx === 0 && dy === 0) return;
    pendingDx += dx * mouseSettings.mouseSensitivity;
    pendingDy += dy * mouseSettings.mouseSensitivity;
    if (!moveScheduled) { moveScheduled = true; requestAnimationFrame(flushMouseMove); }
  });

  function endSurfaceDrag(e) {
    const wasTracked = activePointers.delete(e.pointerId);
    if (activePointers.size === 0) mouseSurfaceEl.classList.remove('active');
    try { mouseSurfaceEl.releasePointerCapture(e.pointerId); } catch {}
    if (!wasTracked || !dragging) return;
    dragging = false;
    if (!moved) apiPost('/api/mouse/click').catch(() => setStatus('Erreur souris', 'err'));
  }
  mouseSurfaceEl.addEventListener('pointerup', endSurfaceDrag);
  mouseSurfaceEl.addEventListener('pointercancel', endSurfaceDrag);
}

// --- Bouton clic dédié (mobile) -------------------------------------------
// Sur téléphone, taper précisément dans le pavé pour "cliquer" est parfois peu
// fiable au doigt (surtout sur un pavé plus grand). On propose donc aussi un
// vrai bouton, bien visible, sous le pavé tactile.
const mouseClickBtn = document.getElementById('mouseClickBtn');
mouseClickBtn?.addEventListener('click', () => {
  mouseClickBtn.classList.add('pressed');
  setTimeout(() => mouseClickBtn.classList.remove('pressed'), 120);
  apiPost('/api/mouse/click').catch(() => setStatus('Erreur souris', 'err'));
});

// --- Rails de défilement --------------------------------------------------
function setupScrollRail(rail) {
  if (!rail) return;
  let lastY = 0;
  rail.addEventListener('pointerdown', (e) => {
    lastY = e.clientY;
    rail.classList.add('active');
    rail.setPointerCapture(e.pointerId);
    e.preventDefault(); e.stopPropagation();
  });
  rail.addEventListener('pointermove', (e) => {
    if (!rail.hasPointerCapture(e.pointerId)) return;
    const dy = e.clientY - lastY; lastY = e.clientY;
    if (dy !== 0) pushScrollDelta(0, dy);
    e.preventDefault(); e.stopPropagation();
  });
  function endRailDrag(e) {
    rail.classList.remove('active');
    try { rail.releasePointerCapture(e.pointerId); } catch {}
    e.stopPropagation();
  }
  rail.addEventListener('pointerup', endRailDrag);
  rail.addEventListener('pointercancel', endRailDrag);
}
setupScrollRail(document.getElementById('scrollRailLeft'));
setupScrollRail(document.getElementById('scrollRailRight'));

// --- Raccourcis clavier globaux (mapping + Ctrl+Maj+M + Ctrl+V + chiffres) --
window.addEventListener('keydown', (e) => {
  if (e.repeat) return;
  if (e.ctrlKey && e.shiftKey && e.key.toLowerCase() === 'm') { e.preventDefault(); toggleMouseCapture(); return; }
  if (document.activeElement && ['INPUT', 'TEXTAREA'].includes(document.activeElement.tagName)) return;

  if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'v') {
    if (!keyboardVisible) return;
    e.preventDefault();
    navigator.clipboard.readText()
      .then(text => text && typeText(text).then(() => { keylogEl.textContent = `Collé : ${text.length} caractère(s)`; }))
      .catch(() => { keylogEl.textContent = "Impossible de lire le presse-papier."; });
    return;
  }

  const hasModifier = e.ctrlKey || e.altKey || e.metaKey;
  if (keyboardVisible && !hasModifier && (e.key === 'Backspace' || e.key === 'Delete')) {
    e.preventDefault();
    deleteText(1).then(() => { keylogEl.textContent = e.key === 'Backspace' ? 'Effacé (Retour arrière)' : 'Effacé (Suppr)'; })
      .catch(() => setStatus('Erreur de saisie', 'err'));
    return;
  }
  if (!hasModifier && /^[0-9]$/.test(e.key)) {
    e.preventDefault();
    keylogEl.textContent = `Touche : ${e.key} → ${e.key}`;
    sendButton(e.key, document.querySelector(`[data-btn="${e.key}"]`));
    return;
  }
  if (keyboardVisible && !hasModifier && /^[\p{L} ]$/u.test(e.key)) {
    e.preventDefault();
    typeText(e.key).then(() => { keylogEl.textContent = `Saisi : "${e.key}"`; })
      .catch(() => setStatus('Erreur de saisie', 'err'));
    return;
  }
  const combo = comboFromEvent(e);
  const name = keyMap[combo];
  if (!name) return;
  e.preventDefault();
  keylogEl.textContent = `Touche : ${comboLabel(combo)} → ${name}`;
  sendButton(name, document.querySelector(`[data-btn="${name}"]`));
});

// Signaler à shell.js que la vue est prête (masque le loader plein écran).
Promise.all([loadKeyBindings(), loadMouseSettings()]).finally(() => {
  window.__viewReady && window.__viewReady();
});
