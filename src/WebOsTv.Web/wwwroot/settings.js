// Vue Paramètres : Apparence (thème), Connexion (TV courante), Souris (sensibilité/scroll),
// CRUD des mappings clavier -> bouton TV.

// ============================================================================
// NOTIFICATION À L'ÉCRAN (déplacé depuis Média)
// ============================================================================
const notifyBtn = document.getElementById('notifyBtn');
const notifyMsg = document.getElementById('notifyMsg');
const notifyCount = document.getElementById('notifyCount');

function updateNotifyCount() {
  if (notifyCount && notifyMsg) notifyCount.textContent = String(notifyMsg.value.length);
}
notifyMsg?.addEventListener('input', updateNotifyCount);
updateNotifyCount();

notifyBtn?.addEventListener('click', async () => {
  const msg = notifyMsg.value.trim();
  if (!msg) return;
  notifyBtn.disabled = true;
  try {
    await apiPost('/api/notify', { message: msg });
    notifyMsg.value = '';
    updateNotifyCount();
  } catch {
    setStatus('Erreur notification', 'err');
  } finally {
    notifyBtn.disabled = false;
  }
});

notifyMsg?.addEventListener('keydown', (e) => {
  if (e.key === 'Enter' && (e.metaKey || e.ctrlKey)) {
    e.preventDefault();
    notifyBtn.click();
  }
});

// ============================================================================
// APPARENCE (thème sombre / clair / auto)
// ============================================================================
const themeSegmented = document.getElementById('themeSegmented');

function markActiveTheme(theme) {
  if (!themeSegmented) return;
  themeSegmented.querySelectorAll('button').forEach(b => {
    b.classList.toggle('active', b.dataset.theme === theme);
  });
}

async function applyTheme(theme, persist = true) {
  document.documentElement.setAttribute('data-theme', theme);
  localStorage.setItem('webostv:theme', theme);
  markActiveTheme(theme);
  if (persist) {
    try { await apiPost('/api/settings/theme', { value: theme }); }
    catch { /* non bloquant : la préférence locale reste appliquée */ }
  }
}

themeSegmented?.querySelectorAll('button').forEach(btn => {
  btn.addEventListener('click', () => applyTheme(btn.dataset.theme));
});

// ============================================================================
// PLEIN ÉCRAN (seul point de sortie de l'app, cf. fullscreen.js)
// ============================================================================
const fsExitBtn = document.getElementById('fsExitBtn');
const fsEnterBtn = document.getElementById('fsEnterBtn');
const fsHint = document.getElementById('fsHint');

function refreshFsHint() {
  if (!fsHint || !window.RePulseFullscreen) return;
  fsHint.textContent = window.RePulseFullscreen.isActive()
    ? 'Actuellement en plein écran.'
    : 'Actuellement en fenêtré — touche/clique n\'importe où pour le réactiver, ou utilise le bouton ci-dessus.';
}

fsExitBtn?.addEventListener('click', () => {
  window.RePulseFullscreen?.exit();
  setTimeout(refreshFsHint, 200);
});
fsEnterBtn?.addEventListener('click', () => {
  window.RePulseFullscreen?.setDisabled(false);
  window.RePulseFullscreen?.enter();
  setTimeout(refreshFsHint, 200);
});
document.addEventListener('fullscreenchange', refreshFsHint);
refreshFsHint();

// ============================================================================
// CONNEXION (affichage TV courante)
// ============================================================================
const settingsHostEl = document.getElementById('settingsHost');
function refreshHostDisplay() {
  if (!settingsHostEl) return;
  const s = window.__tvStatus;
  settingsHostEl.textContent = (s && s.host) ? s.host : '—';
}
setInterval(refreshHostDisplay, 800);

// ============================================================================
// SOURIS
// ============================================================================
const mouseSlider = document.getElementById('msMouseSlider');
const mouseValueEl = document.getElementById('msMouseValue');
const mouseMinusBtn = document.getElementById('msMouseMinus');
const mousePlusBtn = document.getElementById('msMousePlus');

const scrollSlider = document.getElementById('msScrollSlider');
const scrollValueEl = document.getElementById('msScrollValue');
const scrollMinusBtn = document.getElementById('msScrollMinus');
const scrollPlusBtn = document.getElementById('msScrollPlus');

const scrollInvertEl = document.getElementById('msScrollInvert');
const msHintEl = document.getElementById('msHint');

let sensitivityMin = 0.1, sensitivityMax = 3.0, sensitivityStep = 0.1;
function configureSlider(s) { s.min = sensitivityMin; s.max = sensitivityMax; s.step = sensitivityStep; }
function formatSensitivity(v) { return Number(v).toFixed(1); }

async function loadInitialSettings() {
  try {
    const settings = await apiGet('/api/settings');
    sensitivityMin = settings.sensitivityMin;
    sensitivityMax = settings.sensitivityMax;
    sensitivityStep = settings.sensitivityStep;
    configureSlider(mouseSlider);
    configureSlider(scrollSlider);

    mouseSlider.value = settings.mouseSensitivity;
    mouseValueEl.textContent = formatSensitivity(settings.mouseSensitivity);
    scrollSlider.value = settings.scrollSensitivity;
    scrollValueEl.textContent = formatSensitivity(settings.scrollSensitivity);
    scrollInvertEl.checked = !!settings.scrollInvert;

    if (settings.theme) {
      localStorage.setItem('webostv:theme', settings.theme);
      document.documentElement.setAttribute('data-theme', settings.theme);
      markActiveTheme(settings.theme);
    }
  } catch {
    msHintEl.textContent = "Erreur de chargement des réglages.";
    markActiveTheme(localStorage.getItem('webostv:theme') || 'dark');
  }
}

async function saveMouseSensitivity(value) {
  try {
    const res = await apiPost('/api/settings/mouse-sensitivity', { value });
    const body = await res.json();
    mouseSlider.value = body.value;
    mouseValueEl.textContent = formatSensitivity(body.value);
  } catch { msHintEl.textContent = "Erreur (sensibilité souris)."; }
}
async function saveScrollSensitivity(value) {
  try {
    const res = await apiPost('/api/settings/scroll-sensitivity', { value });
    const body = await res.json();
    scrollSlider.value = body.value;
    scrollValueEl.textContent = formatSensitivity(body.value);
  } catch { msHintEl.textContent = "Erreur (sensibilité défilement)."; }
}
async function saveScrollInvert(value) {
  try { await apiPost('/api/settings/scroll-invert', { value }); }
  catch { msHintEl.textContent = "Erreur (inversion défilement)."; }
}

mouseSlider.addEventListener('input', () => { mouseValueEl.textContent = formatSensitivity(mouseSlider.value); });
mouseSlider.addEventListener('change', () => saveMouseSensitivity(Number(mouseSlider.value)));
scrollSlider.addEventListener('input', () => { scrollValueEl.textContent = formatSensitivity(scrollSlider.value); });
scrollSlider.addEventListener('change', () => saveScrollSensitivity(Number(scrollSlider.value)));
scrollInvertEl.addEventListener('change', () => saveScrollInvert(scrollInvertEl.checked));

function clampStep(v) { return Math.min(sensitivityMax, Math.max(sensitivityMin, Math.round(v / sensitivityStep) * sensitivityStep)); }
mouseMinusBtn.addEventListener('click', () => saveMouseSensitivity(clampStep(Number(mouseSlider.value) - sensitivityStep)));
mousePlusBtn.addEventListener('click', () => saveMouseSensitivity(clampStep(Number(mouseSlider.value) + sensitivityStep)));
scrollMinusBtn.addEventListener('click', () => saveScrollSensitivity(clampStep(Number(scrollSlider.value) - sensitivityStep)));
scrollPlusBtn.addEventListener('click', () => saveScrollSensitivity(clampStep(Number(scrollSlider.value) + sensitivityStep)));

// ============================================================================
// TOUCHES (mapping clavier)
// ============================================================================
const keyEl = document.getElementById('kbKey');
const actionEl = document.getElementById('kbAction');
const customWrap = document.getElementById('kbCustomWrap');
const customEl = document.getElementById('kbCustom');
const captureBtn = document.getElementById('kbCapture');
const saveBtn = document.getElementById('kbSave');
const resetBtn = document.getElementById('kbReset');
const hintEl = document.getElementById('kbFormHint');
const tableBody = document.getElementById('kbTableBody');
const emptyEl = document.getElementById('kbEmpty');

async function buildActionOptions() {
  actionEl.innerHTML = '';
  try {
    const groups = await apiGet('/api/tv-actions');
    groups.forEach(({ group, actions }) => {
      const optgroup = document.createElement('optgroup');
      optgroup.label = group;
      actions.forEach(name => {
        const opt = document.createElement('option');
        opt.value = name; opt.textContent = name;
        optgroup.appendChild(opt);
      });
      actionEl.appendChild(optgroup);
    });
  } catch { hintEl.textContent = "Erreur de chargement des actions TV."; }
  const custom = document.createElement('option');
  custom.value = '__custom__'; custom.textContent = 'Personnalisé…';
  actionEl.appendChild(custom);
}

actionEl.addEventListener('change', () => {
  customWrap.style.display = actionEl.value === '__custom__' ? 'flex' : 'none';
});

function keyLabel(key) { return comboLabel(key); }

let capturing = false;
captureBtn.addEventListener('click', () => {
  if (capturing) return;
  capturing = true;
  captureBtn.textContent = 'Appuie sur une touche…';
  const onKey = (e) => {
    e.preventDefault();
    e.stopPropagation();
    if (['Control', 'Alt', 'Shift', 'Meta'].includes(e.key)) return;
    keyEl.value = comboFromEvent(e);
    capturing = false;
    captureBtn.textContent = 'Capturer';
    window.removeEventListener('keydown', onKey, true);
  };
  window.addEventListener('keydown', onKey, true);
});

function resetForm() {
  keyEl.value = ''; actionEl.selectedIndex = 0;
  customWrap.style.display = 'none'; customEl.value = '';
  hintEl.textContent = '';
}
resetBtn.addEventListener('click', resetForm);

saveBtn.addEventListener('click', async () => {
  const key = keyEl.value;
  const action = actionEl.value === '__custom__' ? customEl.value.trim().toUpperCase() : actionEl.value;
  if (!key)    { hintEl.textContent = "Capture une touche avant d'enregistrer."; return; }
  if (!action) { hintEl.textContent = 'Choisis ou saisis une action.'; return; }
  try {
    await apiPost('/api/keybindings', { key, action });
    resetForm(); await loadBindings();
    if (window.loadKeyBindings) await window.loadKeyBindings();
  } catch { hintEl.textContent = "Erreur lors de l'enregistrement."; }
});

async function deleteBinding(key) {
  if (!confirm(`Supprimer le mapping pour "${keyLabel(key)}" ?`)) return;
  try {
    const res = await fetch(`/api/keybindings/${encodeURIComponent(key)}`, { method: 'DELETE' });
    if (!res.ok) throw new Error(await res.text());
    await loadBindings();
    if (window.loadKeyBindings) await window.loadKeyBindings();
  } catch { setStatus('Erreur suppression', 'err'); }
}

function editBinding(key, action) {
  keyEl.value = key;
  const known = actionEl.querySelector(`option[value="${CSS.escape(action)}"]`);
  if (known) { actionEl.value = action; customWrap.style.display = 'none'; }
  else { actionEl.value = '__custom__'; customEl.value = action; customWrap.style.display = 'flex'; }
  hintEl.textContent = `Modification de "${keyLabel(key)}" — enregistre pour mettre à jour.`;
}

async function loadBindings() {
  try {
    const map = await apiGet('/api/keybindings');
    const entries = Object.entries(map).sort((a, b) => a[0].localeCompare(b[0]));
    tableBody.innerHTML = '';
    emptyEl.style.display = entries.length ? 'none' : 'block';
    entries.forEach(([key, action]) => {
      const tr = document.createElement('tr');
      const tdKey = document.createElement('td'); tdKey.textContent = keyLabel(key);
      const tdAction = document.createElement('td'); tdAction.textContent = action;
      const tdOps = document.createElement('td');
      const editB = document.createElement('button');
      editB.textContent = 'Modifier'; editB.type = 'button'; editB.className = 'ghost';
      editB.addEventListener('click', () => editBinding(key, action));
      const delB = document.createElement('button');
      delB.textContent = 'Supprimer'; delB.type = 'button'; delB.className = 'ghost';
      delB.addEventListener('click', () => deleteBinding(key));
      tdOps.appendChild(editB); tdOps.appendChild(delB);
      tr.appendChild(tdKey); tr.appendChild(tdAction); tr.appendChild(tdOps);
      tableBody.appendChild(tr);
    });
  } catch { setStatus('Erreur de chargement', 'err'); }
}

Promise.all([loadInitialSettings(), buildActionOptions().then(loadBindings)])
  .finally(() => window.__viewReady && window.__viewReady());
