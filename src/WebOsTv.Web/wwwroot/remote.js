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
