const statusEl = document.getElementById('status');
const keylogEl = document.getElementById('keylog');

function setStatus(text, cls) {
  statusEl.textContent = text;
  statusEl.className = cls || '';
}

async function api(path, body) {
  const res = await fetch(path, {
    method: 'POST',
    headers: body ? { 'Content-Type': 'application/json' } : undefined,
    body: body ? JSON.stringify(body) : undefined
  });
  if (!res.ok) {
    const text = await res.text().catch(() => res.statusText);
    throw new Error(text || res.statusText);
  }
  return res;
}

async function refreshStatus() {
  try {
    const res = await fetch('/api/status');
    const data = await res.json();
    if (data.connected) {
      setStatus(`Connecté à ${data.host}`, 'ok');
    } else {
      setStatus('Non connecté', '');
    }
  } catch {
    setStatus('Erreur de statut', 'err');
  }
}

document.getElementById('connectBtn').addEventListener('click', async () => {
  const host = document.getElementById('host').value.trim();
  const secure = document.getElementById('secure').checked;
  if (!host) return;
  setStatus('Connexion en cours... (accepte sur la TV si demandé)', '');
  try {
    await api('/api/connect', { host, secure });
    await refreshStatus();
  } catch (err) {
    setStatus('Échec: ' + err.message, 'err');
  }
});

document.getElementById('disconnectBtn').addEventListener('click', async () => {
  await api('/api/disconnect');
  await refreshStatus();
});

document.getElementById('notifyBtn').addEventListener('click', async () => {
  const msg = document.getElementById('notifyMsg').value.trim();
  if (!msg) return;
  try {
    await api('/api/notify', { message: msg });
    document.getElementById('notifyMsg').value = '';
  } catch (err) {
    setStatus('Échec notification: ' + err.message, 'err');
  }
});

// Un seul bouton en vol à la fois par nom, pour éviter de spammer le
// websocket si l'utilisateur reste appuyé (répétition automatique du clavier).
const inFlight = new Set();

async function sendButton(name, el) {
  if (inFlight.has(name)) return;
  inFlight.add(name);
  if (el) el.classList.add('pressed');
  try {
    await api('/api/button', { name });
  } catch (err) {
    setStatus('Erreur: ' + err.message, 'err');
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
  // Ignore les répétitions clavier (touche maintenue) pour ne pas saturer la TV,
  // et laisse le clavier fonctionner normalement dans les champs texte.
  if (e.repeat) return;
  if (document.activeElement && ['INPUT', 'TEXTAREA'].includes(document.activeElement.tagName)) return;

  const name = keyMap[e.key];
  if (!name) return;

  e.preventDefault();
  keylogEl.textContent = `Touche : ${e.key} → ${name}`;
  const btnEl = document.querySelector(`[data-btn="${name}"]`);
  sendButton(name, btnEl);
});

refreshStatus();
setInterval(refreshStatus, 5000);
