// Vue Média : contrôles de lecture + notification à l'écran.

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

const notifyBtn = document.getElementById('notifyBtn');
const notifyMsg = document.getElementById('notifyMsg');
const notifyCount = document.getElementById('notifyCount');

function updateCount() {
  if (notifyCount) notifyCount.textContent = String(notifyMsg.value.length);
}
notifyMsg.addEventListener('input', updateCount);
updateCount();

notifyBtn.addEventListener('click', async () => {
  const msg = notifyMsg.value.trim();
  if (!msg) return;
  notifyBtn.disabled = true;
  try {
    await apiPost('/api/notify', { message: msg });
    notifyMsg.value = '';
    updateCount();
  } catch {
    setStatus('Erreur notification', 'err');
  } finally {
    notifyBtn.disabled = false;
  }
});

notifyMsg.addEventListener('keydown', (e) => {
  if (e.key === 'Enter' && (e.metaKey || e.ctrlKey)) {
    e.preventDefault();
    notifyBtn.click();
  }
});
