// Vue Télécommande : D-pad, Accueil/Retour/Menu, Volume/Chaîne, raccourcis clavier.
// Le statut de connexion, la barre de nav et la garde sont gérés dans shell.js.

const keylogEl = document.getElementById('keylog');

// Un seul envoi en vol par bouton, pour ne pas saturer le websocket si
// l'utilisateur reste appuyé (répétition automatique du clavier).
const inFlight = new Set();

async function sendButton(name, el) {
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

// --- Mode saisie sur la TV : clavier virtuel affiché côté TV --------------
// Interrogé à part (plus souvent que le poll de statut de shell.js) pour que
// la bascule "lettre = raccourci" / "lettre = texte" reste réactive.
let keyboardVisible = false;

async function pollKeyboardState() {
  try {
    const status = await getStatus();
    keyboardVisible = !!status.keyboardVisible;
  } catch { /* on retentera au prochain tick */ }
}
pollKeyboardState();
setInterval(pollKeyboardState, 1200);

async function typeText(text) {
  await apiPost('/api/type', { text });
}

async function deleteText(count = 1) {
  await apiPost('/api/delete', { count });
}

// --- Réglages souris (chargés depuis la base, cf. vue Paramètres) --------
// Valeurs neutres de secours si /api/settings est injoignable, cohérentes
// avec les défauts stockés côté serveur (AppDatabase : mouse=1, scroll=0.5).
let mouseSettings = { mouseSensitivity: 1, scrollSensitivity: 0.5, scrollInvert: false };

async function loadMouseSettings() {
  try {
    mouseSettings = await apiGet('/api/settings');
  } catch { /* on garde les valeurs neutres de secours ci-dessus */ }
}
loadMouseSettings();

// --- Contrôle souris : capture les déplacements de la souris du PC et les
// retransmet à la TV comme mouvement du pointeur (Magic Remote). Activable
// par Ctrl+Maj+M ou par le bouton dédié ; Échap désactive (comportement
// natif du navigateur en sortie de Pointer Lock, pas de code à écrire).
const mouseToggleBtn = document.getElementById('mouseToggleBtn');
let mouseCaptureActive = false;

function setMouseCaptureUi(active) {
  mouseCaptureActive = active;
  if (!mouseToggleBtn) return;
  mouseToggleBtn.classList.toggle('active', active);
  mouseToggleBtn.textContent = active ? '🖱️ Souris activée (Échap pour arrêter)' : '🖱️ Activer la souris';
}

function toggleMouseCapture() {
  if (mouseCaptureActive) {
    document.exitPointerLock?.();
    return;
  }
  if (!document.body.requestPointerLock) {
    // Cas typique : navigateur mobile (pas de curseur de souris à
    // verrouiller). On ne bloque pas l'utilisateur pour autant : le pavé
    // tactile plus bas fonctionne indépendamment du Pointer Lock.
    keylogEl.textContent = "Verrouillage souris non supporté ici : utilisez le pavé tactile ci-dessous.";
    return;
  }
  // requestPointerLock() renvoie désormais une Promise dans les navigateurs
  // récents (Chrome/Edge/Firefox) : une requête refusée (contexte non
  // sécurisé, page sans focus, ré-appel trop rapide après Échap, etc.)
  // rejette silencieusement cette Promise. Sans .catch ici, l'échec est
  // invisible pour l'utilisateur ("bouton sans effet") : c'était le bug.
  const result = document.body.requestPointerLock();
  if (result && typeof result.catch === 'function') {
    result.catch((err) => {
      keylogEl.textContent = `Verrouillage souris refusé (${err?.name || 'erreur'}) : utilisez le pavé tactile ci-dessous.`;
    });
  }
}

document.addEventListener('pointerlockchange', () => {
  setMouseCaptureUi(document.pointerLockElement === document.body);
});

// pointerlockerror : couvre le cas des navigateurs qui ne renvoient pas de
// Promise (ancien Chrome, Safari) et communiquent l'échec uniquement via cet
// évènement — sans lui, ces navigateurs restaient eux aussi silencieux.
document.addEventListener('pointerlockerror', () => {
  keylogEl.textContent = "Verrouillage souris refusé par le navigateur : utilisez le pavé tactile ci-dessous.";
});

mouseToggleBtn?.addEventListener('click', toggleMouseCapture);

// mousemove peut déclencher des dizaines d'évènements/seconde : on accumule
// les deltas et on les envoie au rythme de l'affichage (requestAnimationFrame)
// pour ne pas saturer l'API avec un appel par évènement.
let pendingDx = 0, pendingDy = 0, moveScheduled = false;

function flushMouseMove() {
  moveScheduled = false;
  if (pendingDx === 0 && pendingDy === 0) return;
  // Les évènements Pointer (souris ET doigt) peuvent produire des deltas
  // non entiers (coordonnées sub-pixel, courant sur écrans tactiles/HiDPI),
  // contrairement à movementX/Y du Pointer Lock qui sont toujours entiers.
  // L'API TV (MoveRequest.Dx/Dy) attend des int : un delta flottant fait
  // échouer la désérialisation JSON avec un 400 Bad Request. On arrondit,
  // en conservant le reste fractionnaire pour le prochain envoi afin de ne
  // pas perdre de précision sur des petits mouvements lents.
  const dx = Math.round(pendingDx);
  const dy = Math.round(pendingDy);
  pendingDx -= dx;
  pendingDy -= dy;
  if (dx === 0 && dy === 0) return;
  apiPost('/api/mouse/move', { dx, dy }).catch(() => {});
}

document.addEventListener('mousemove', (e) => {
  if (!mouseCaptureActive) return;
  pendingDx += (e.movementX || 0) * mouseSettings.mouseSensitivity;
  pendingDy += (e.movementY || 0) * mouseSettings.mouseSensitivity;
  if (!moveScheduled) {
    moveScheduled = true;
    requestAnimationFrame(flushMouseMove);
  }
});

document.addEventListener('mousedown', (e) => {
  if (!mouseCaptureActive) return;
  e.preventDefault();
  apiPost('/api/mouse/click').catch(() => setStatus('Erreur souris', 'err'));
});

// La molette continue de générer des évènements 'wheel' normaux pendant le
// Pointer Lock (seuls le curseur et son mouvement sont "capturés", pas la
// molette) : il ne manquait qu'un écouteur pour la relayer. Même logique de
// regroupement par requestAnimationFrame que pour les déplacements, pour ne
// pas saturer l'API si la molette défile vite.
let pendingScrollDx = 0, pendingScrollDy = 0, scrollScheduled = false;

function flushMouseScroll() {
  scrollScheduled = false;
  if (pendingScrollDx === 0 && pendingScrollDy === 0) return;
  // Même précaution que flushMouseMove : deltaX/deltaY de l'évènement
  // 'wheel' peuvent être fractionnaires (molettes à défilement fin,
  // trackpads précision), alors que ScrollRequest.Dx/Dy sont des int.
  const dx = Math.round(pendingScrollDx);
  const dy = Math.round(pendingScrollDy);
  pendingScrollDx -= dx;
  pendingScrollDy -= dy;
  if (dx === 0 && dy === 0) return;
  apiPost('/api/mouse/scroll', { dx, dy }).catch(() => {});
}

document.addEventListener('wheel', (e) => {
  if (!mouseCaptureActive) return;
  e.preventDefault();
  // Sensibilité + inversion appliquées ici, à l'accumulation, pour que le
  // reliquat conservé par flushMouseScroll (cf. plus haut) reste dans la
  // même unité "déjà mise à l'échelle" d'un appel à l'autre.
  const invert = mouseSettings.scrollInvert ? -1 : 1;
  pendingScrollDx += e.deltaX * mouseSettings.scrollSensitivity * invert;
  pendingScrollDy += e.deltaY * mouseSettings.scrollSensitivity * invert;
  if (!scrollScheduled) {
    scrollScheduled = true;
    requestAnimationFrame(flushMouseScroll);
  }
}, { passive: false });

// --- Pavé tactile (souris ET doigt) -----------------------------------
// Contrairement au Pointer Lock ci-dessus (pensé pour desktop : il faut
// une souris système à "capturer"), cette surface utilise les Pointer
// Events standard, disponibles aussi bien à la souris qu'au doigt sur
// mobile/tablette, sans permission ni API indisponible sur ces appareils.
const mouseSurface = document.getElementById('mouseSurface');

if (mouseSurface) {
  let dragging = false;
  let lastX = 0, lastY = 0;
  let startX = 0, startY = 0;
  let moved = false;
  const TAP_MOVE_THRESHOLD = 8; // px : en dessous, on considère que c'est un tap = clic

  mouseSurface.addEventListener('pointerdown', (e) => {
    dragging = true;
    moved = false;
    lastX = startX = e.clientX;
    lastY = startY = e.clientY;
    mouseSurface.classList.add('active');
    mouseSurface.setPointerCapture(e.pointerId);
    e.preventDefault();
  });

  mouseSurface.addEventListener('pointermove', (e) => {
    if (!dragging) return;
    const dx = e.clientX - lastX;
    const dy = e.clientY - lastY;
    lastX = e.clientX;
    lastY = e.clientY;
    if (Math.abs(e.clientX - startX) > TAP_MOVE_THRESHOLD || Math.abs(e.clientY - startY) > TAP_MOVE_THRESHOLD) {
      moved = true;
    }
    if (dx === 0 && dy === 0) return;
    pendingDx += dx * mouseSettings.mouseSensitivity;
    pendingDy += dy * mouseSettings.mouseSensitivity;
    if (!moveScheduled) {
      moveScheduled = true;
      requestAnimationFrame(flushMouseMove);
    }
    e.preventDefault();
  });

  function endSurfaceDrag(e) {
    if (!dragging) return;
    dragging = false;
    mouseSurface.classList.remove('active');
    try { mouseSurface.releasePointerCapture(e.pointerId); } catch { /* déjà relâché */ }
    // Un déplacement minime entre pointerdown et pointerup = intention de
    // clic (comme un tap sur un vrai trackpad), pas de glissement du curseur.
    if (!moved) {
      apiPost('/api/mouse/click').catch(() => setStatus('Erreur souris', 'err'));
    }
  }

  mouseSurface.addEventListener('pointerup', endSurfaceDrag);
  mouseSurface.addEventListener('pointercancel', endSurfaceDrag);
}

window.addEventListener('keydown', (e) => {
  if (e.repeat) return;

  // Ctrl+Maj+M : active/désactive le contrôle souris, y compris quand un
  // champ a le focus (contrairement aux autres raccourcis ci-dessous).
  if (e.ctrlKey && e.shiftKey && e.key.toLowerCase() === 'm') {
    e.preventDefault();
    toggleMouseCapture();
    return;
  }

  if (document.activeElement && ['INPUT', 'TEXTAREA'].includes(document.activeElement.tagName)) return;

  // Ctrl+V : colle le contenu du presse-papier dans le champ de saisie
  // actuellement affiché sur la TV (uniquement pertinent en mode saisie).
  if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'v') {
    if (!keyboardVisible) return;
    e.preventDefault();
    navigator.clipboard.readText()
      .then(text => {
        if (!text) return;
        return typeText(text).then(() => {
          keylogEl.textContent = `Collé : ${text.length} caractère(s)`;
        });
      })
      .catch(() => {
        keylogEl.textContent = "Impossible de lire le presse-papier (autorisation refusée ?).";
      });
    return;
  }

  const hasModifier = e.ctrlKey || e.altKey || e.metaKey;

  // Retour arrière / Suppr en mode saisie : édite le champ affiché sur la TV
  // au lieu d'être interprété comme le raccourci "Retour" du mapping — sans
  // quoi il était impossible de corriger une faute de frappe.
  if (keyboardVisible && !hasModifier && (e.key === 'Backspace' || e.key === 'Delete')) {
    e.preventDefault();
    deleteText(1)
      .then(() => { keylogEl.textContent = e.key === 'Backspace' ? 'Effacé (Retour arrière)' : 'Effacé (Suppr)'; })
      .catch(() => setStatus('Erreur de saisie', 'err'));
    return;
  }

  // Chiffres sans modificateur : toujours envoyés directement à la TV comme
  // un appui de télécommande, qu'un champ de saisie soit ouvert ou non.
  // Avec un modificateur (ex: Alt+1), on laisse tomber dans le mapping
  // combo ci-dessous plutôt que de forcer l'envoi du chiffre brut.
  if (!hasModifier && /^[0-9]$/.test(e.key)) {
    e.preventDefault();
    keylogEl.textContent = `Touche : ${e.key} → ${e.key}`;
    const digitEl = document.querySelector(`[data-btn="${e.key}"]`);
    sendButton(e.key, digitEl);
    return;
  }

  // Lettres (espace compris) sans modificateur : saisies comme texte
  // uniquement quand la TV affiche son clavier virtuel. Les raccourcis
  // lettre ne sont plus disponibles seuls (ils entraient en conflit avec la
  // saisie) : ils passent désormais par Alt+lettre, géré par le mapping
  // combo ci-dessous, qui reste actif même en mode saisie.
  if (keyboardVisible && !hasModifier && /^[\p{L} ]$/u.test(e.key)) {
    e.preventDefault();
    typeText(e.key)
      .then(() => { keylogEl.textContent = `Saisi : "${e.key}"`; })
      .catch(() => setStatus('Erreur de saisie', 'err'));
    return;
  }

  const combo = comboFromEvent(e);
  const name = keyMap[combo];
  if (!name) return;

  e.preventDefault();
  keylogEl.textContent = `Touche : ${comboLabel(combo)} → ${name}`;
  const btnEl = document.querySelector(`[data-btn="${name}"]`);
  sendButton(name, btnEl);
});
