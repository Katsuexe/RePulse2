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

window.addEventListener('keydown', (e) => {
  if (e.repeat) return;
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

  // Chiffres : toujours envoyés directement à la TV comme un appui de
  // télécommande, qu'un champ de saisie soit ouvert ou non.
  if (/^[0-9]$/.test(e.key)) {
    e.preventDefault();
    keylogEl.textContent = `Touche : ${e.key} → ${e.key}`;
    const digitEl = document.querySelector(`[data-btn="${e.key}"]`);
    sendButton(e.key, digitEl);
    return;
  }

  // Lettres (espace compris) : saisies comme texte uniquement quand la TV
  // affiche son clavier virtuel ; sinon elles restent disponibles comme
  // raccourcis (h, m, ...) via le mapping ci-dessous.
  if (keyboardVisible && /^[\p{L} ]$/u.test(e.key)) {
    e.preventDefault();
    typeText(e.key)
      .then(() => { keylogEl.textContent = `Saisi : "${e.key}"`; })
      .catch(() => setStatus('Erreur de saisie', 'err'));
    return;
  }

  const name = keyMap[e.key];
  if (!name) return;

  e.preventDefault();
  keylogEl.textContent = `Touche : ${e.key} → ${name}`;
  const btnEl = document.querySelector(`[data-btn="${name}"]`);
  sendButton(name, btnEl);
});
