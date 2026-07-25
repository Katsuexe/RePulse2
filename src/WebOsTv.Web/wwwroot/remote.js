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

// --- Clavier du PC = télécommande ---
const keyMap = {
  ArrowLeft: 'LEFT',
  ArrowRight: 'RIGHT',
  ArrowUp: 'UP',
  ArrowDown: 'DOWN',
  Enter: 'OK',
  Escape: 'BACK',
  Backspace: 'BACK',
  ' ': 'PLAY',
  '+': 'VOLUMEUP',
  '-': 'VOLUMEDOWN',
  PageUp: 'CHANNELUP',
  PageDown: 'CHANNELDOWN',
  h: 'HOME',
  H: 'HOME',
  m: 'MUTE',
  M: 'MUTE',
};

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
