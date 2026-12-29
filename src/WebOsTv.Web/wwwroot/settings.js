// Vue Paramètres : Apparence (thème), Connexion, Plein écran, Souris,
// Notification TV, Mappings clavier → refonte en onglets.

// ============================================================================
// NAVIGATION PAR ONGLETS
// ============================================================================
const settingsTabs   = document.querySelectorAll('.settings-tab');
const settingsPanels = document.querySelectorAll('.settings-panel');

function switchSettingsTab(tabName) {
  settingsTabs.forEach(t => {
    const active = t.dataset.tab === tabName;
    t.classList.toggle('active', active);
    t.setAttribute('aria-selected', active);
  });
  settingsPanels.forEach(p => {
    p.hidden = p.id !== `settings-panel-${tabName}`;
  });
  sessionStorage.setItem('settings-tab', tabName);
}

settingsTabs.forEach(tab => {
  tab.addEventListener('click', () => switchSettingsTab(tab.dataset.tab));
});

// Restaure le dernier onglet visité (ou Général par défaut)
switchSettingsTab(sessionStorage.getItem('settings-tab') || 'general');

// ============================================================================
// NOTIFICATION À L'ÉCRAN
// ============================================================================
const notifyBtn   = document.getElementById('notifyBtn');
const notifyMsg   = document.getElementById('notifyMsg');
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
    catch { /* non bloquant */ }
  }
}

themeSegmented?.querySelectorAll('button').forEach(btn => {
  btn.addEventListener('click', () => applyTheme(btn.dataset.theme));
});

// ============================================================================
// PLEIN ÉCRAN
// ============================================================================
const fsExitBtn  = document.getElementById('fsExitBtn');
const fsEnterBtn = document.getElementById('fsEnterBtn');
const fsHint     = document.getElementById('fsHint');

function refreshFsHint() {
  if (!fsHint || !window.RePulseFullscreen) return;
  fsHint.textContent = window.RePulseFullscreen.isActive()
    ? 'Actuellement en plein écran.'
    : 'Fenêtré — clique Activer pour revenir en plein écran.';
}

fsExitBtn?.addEventListener('click', () => { window.RePulseFullscreen?.exit(); setTimeout(refreshFsHint, 200); });
fsEnterBtn?.addEventListener('click', () => {
  window.RePulseFullscreen?.setDisabled(false);
  window.RePulseFullscreen?.enter();
  setTimeout(refreshFsHint, 200);
});
document.addEventListener('fullscreenchange', refreshFsHint);
refreshFsHint();

// ============================================================================
// CONNEXION (affichage TV courante et Ping)
// ============================================================================
const settingsHostEl = document.getElementById('settingsHost');
const pingSlider = document.getElementById('pingIntervalSlider');
const pingValueEl = document.getElementById('pingIntervalValue');

function refreshHostDisplay(s) {
  if (!settingsHostEl) return;
  settingsHostEl.textContent = (s && s.host) ? s.host : '—';
}
window.addEventListener('tv-status', (e) => refreshHostDisplay(e.detail));

async function savePingInterval(value) {
  try {
    const res = await apiPost('/api/settings/ping-interval', { value });
    const body = await res.json();
    if (pingSlider) pingSlider.value = body.value;
    if (pingValueEl) pingValueEl.textContent = body.value;
  } catch { }
}

pingSlider?.addEventListener('input', () => { if (pingValueEl) pingValueEl.textContent = pingSlider.value; });
pingSlider?.addEventListener('change', () => savePingInterval(Number(pingSlider.value)));

// ============================================================================
// SOURIS
// ============================================================================
const mouseSlider  = document.getElementById('msMouseSlider');
const mouseValueEl = document.getElementById('msMouseValue');
const mouseMinusBtn = document.getElementById('msMouseMinus');
const mousePlusBtn  = document.getElementById('msMousePlus');

const scrollSlider  = document.getElementById('msScrollSlider');
const scrollValueEl = document.getElementById('msScrollValue');
const scrollMinusBtn = document.getElementById('msScrollMinus');
const scrollPlusBtn  = document.getElementById('msScrollPlus');

const scrollInvertEl = document.getElementById('msScrollInvert');
const msHintEl       = document.getElementById('msHint');

let sensitivityMin = 0.1, sensitivityMax = 3.0, sensitivityStep = 0.1;
function configureSlider(s) { s.min = sensitivityMin; s.max = sensitivityMax; s.step = sensitivityStep; }
function formatSensitivity(v) { return Number(v).toFixed(1); }

async function loadInitialSettings() {
  try {
    const settings = await apiGet('/api/settings');
    sensitivityMin  = settings.sensitivityMin;
    sensitivityMax  = settings.sensitivityMax;
    sensitivityStep = settings.sensitivityStep;
    configureSlider(mouseSlider);
    configureSlider(scrollSlider);

    if (pingSlider) {
      pingSlider.value = settings.pingInterval || 5;
      if (pingValueEl) pingValueEl.textContent = settings.pingInterval || 5;
    }

    mouseSlider.value  = settings.mouseSensitivity;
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
    if (msHintEl) msHintEl.textContent = 'Erreur de chargement des réglages.';
    markActiveTheme(localStorage.getItem('webostv:theme') || 'dark');
  }
}

async function saveMouseSensitivity(value) {
  try {
    const res  = await apiPost('/api/settings/mouse-sensitivity', { value });
    const body = await res.json();
    mouseSlider.value = body.value;
    mouseValueEl.textContent = formatSensitivity(body.value);
  } catch { if (msHintEl) msHintEl.textContent = 'Erreur (sensibilité souris).'; }
}
async function saveScrollSensitivity(value) {
  try {
    const res  = await apiPost('/api/settings/scroll-sensitivity', { value });
    const body = await res.json();
    scrollSlider.value = body.value;
    scrollValueEl.textContent = formatSensitivity(body.value);
  } catch { if (msHintEl) msHintEl.textContent = 'Erreur (sensibilité défilement).'; }
}
async function saveScrollInvert(value) {
  try { await apiPost('/api/settings/scroll-invert', { value }); }
  catch { if (msHintEl) msHintEl.textContent = 'Erreur (inversion défilement).'; }
}

mouseSlider?.addEventListener('input',  () => { mouseValueEl.textContent = formatSensitivity(mouseSlider.value); });
mouseSlider?.addEventListener('change', () => saveMouseSensitivity(Number(mouseSlider.value)));
scrollSlider?.addEventListener('input',  () => { scrollValueEl.textContent = formatSensitivity(scrollSlider.value); });
scrollSlider?.addEventListener('change', () => saveScrollSensitivity(Number(scrollSlider.value)));
scrollInvertEl?.addEventListener('change', () => saveScrollInvert(scrollInvertEl.checked));

function clampStep(v) { return Math.min(sensitivityMax, Math.max(sensitivityMin, Math.round(v / sensitivityStep) * sensitivityStep)); }
mouseMinusBtn?.addEventListener('click', () => saveMouseSensitivity(clampStep(Number(mouseSlider.value) - sensitivityStep)));
mousePlusBtn?.addEventListener('click',  () => saveMouseSensitivity(clampStep(Number(mouseSlider.value) + sensitivityStep)));
scrollMinusBtn?.addEventListener('click',() => saveScrollSensitivity(clampStep(Number(scrollSlider.value) - sensitivityStep)));
scrollPlusBtn?.addEventListener('click', () => saveScrollSensitivity(clampStep(Number(scrollSlider.value) + sensitivityStep)));

// ============================================================================
// TOUCHES (mapping clavier)
// ============================================================================
const keyEl        = document.getElementById('kbKey');         // input hidden
const keyDisplayEl = document.getElementById('kbKeyDisplay');  // affichage <kbd>
const captureLabelEl = document.getElementById('kbCaptureLabel');
const actionEl     = document.getElementById('kbAction');
const customWrap   = document.getElementById('kbCustomWrap');
const customEl     = document.getElementById('kbCustom');
const captureBtn   = document.getElementById('kbCapture');
const saveBtn      = document.getElementById('kbSave');
const resetBtn     = document.getElementById('kbReset');
const hintEl       = document.getElementById('kbFormHint');
const bindingsListEl = document.getElementById('kbBindingsList');
const emptyEl      = document.getElementById('kbEmpty');

function renderCapturedKey(combo) {
  if (!keyDisplayEl) return;
  keyDisplayEl.innerHTML = '';
  if (!combo) return;
  combo.split('+').forEach((part, i) => {
    if (i > 0) {
      const plus = document.createElement('span');
      plus.className = 'kb-chip-arrow';
      plus.textContent = '+';
      keyDisplayEl.appendChild(plus);
    }
    const kbd = document.createElement('kbd');
    kbd.textContent = part;
    keyDisplayEl.appendChild(kbd);
  });
}

async function buildActionOptions() {
  if (!actionEl) return;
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
  } catch { if (hintEl) hintEl.textContent = 'Erreur de chargement des actions TV.'; }
  const custom = document.createElement('option');
  custom.value = '__custom__'; custom.textContent = 'Personnalisé…';
  actionEl.appendChild(custom);
}

actionEl?.addEventListener('change', () => {
  if (customWrap) customWrap.style.display = actionEl.value === '__custom__' ? 'flex' : 'none';
});

let capturing = false;
captureBtn?.addEventListener('click', () => {
  if (capturing) return;
  capturing = true;
  captureBtn.classList.add('capturing');
  if (captureLabelEl) captureLabelEl.textContent = 'Appuie sur une touche…';
  const onKey = (e) => {
    e.preventDefault();
    e.stopPropagation();
    if (['Control', 'Alt', 'Shift', 'Meta'].includes(e.key)) return;
    const combo = comboFromEvent(e);
    if (keyEl) keyEl.value = combo;
    renderCapturedKey(comboLabel(combo));
    capturing = false;
    captureBtn.classList.remove('capturing');
    if (captureLabelEl) captureLabelEl.textContent = 'Capturer une touche…';
    window.removeEventListener('keydown', onKey, true);
  };
  window.addEventListener('keydown', onKey, true);
});

function resetForm() {
  if (keyEl) keyEl.value = '';
  renderCapturedKey('');
  if (actionEl) actionEl.selectedIndex = 0;
  if (customWrap) customWrap.style.display = 'none';
  if (customEl) customEl.value = '';
  if (hintEl) hintEl.textContent = '';
}
resetBtn?.addEventListener('click', resetForm);

saveBtn?.addEventListener('click', async () => {
  const key    = keyEl?.value;
  const action = actionEl?.value === '__custom__' ? customEl?.value.trim().toUpperCase() : actionEl?.value;
  if (!key)    { if (hintEl) hintEl.textContent = "Capture une touche avant d'enregistrer."; return; }
  if (!action) { if (hintEl) hintEl.textContent = 'Choisis ou saisis une action.'; return; }
  try {
    await apiPost('/api/keybindings', { key, action });
    resetForm();
    await loadBindings();
    if (window.loadKeyBindings) await window.loadKeyBindings();
  } catch { if (hintEl) hintEl.textContent = "Erreur lors de l'enregistrement."; }
});

async function deleteBinding(key) {
  if (!confirm(`Supprimer le mapping pour "${comboLabel(key)}" ?`)) return;
  try {
    const res = await fetch(apiUrl(`/api/keybindings/${encodeURIComponent(key)}`), { method: 'DELETE' });
    if (!res.ok) throw new Error(await res.text());
    await loadBindings();
    if (window.loadKeyBindings) await window.loadKeyBindings();
  } catch { setStatus('Erreur suppression', 'err'); }
}

function editBinding(key, action) {
  if (keyEl) keyEl.value = key;
  renderCapturedKey(comboLabel(key));
  const known = actionEl?.querySelector(`option[value="${CSS.escape(action)}"]`);
  if (known) {
    actionEl.value = action;
    if (customWrap) customWrap.style.display = 'none';
  } else {
    if (actionEl) actionEl.value = '__custom__';
    if (customEl) customEl.value = action;
    if (customWrap) customWrap.style.display = 'flex';
  }
  if (hintEl) hintEl.textContent = `Modification de "${comboLabel(key)}" — enregistre pour mettre à jour.`;
  // Naviguer vers l'onglet clavier si besoin
  switchSettingsTab('keyboard');
}

async function loadBindings() {
  if (!bindingsListEl) return;
  try {
    const map     = await apiGet('/api/keybindings');
    const entries = Object.entries(map).sort((a, b) => a[0].localeCompare(b[0]));
    bindingsListEl.innerHTML = '';
    if (emptyEl) emptyEl.style.display = entries.length ? 'none' : 'block';

    entries.forEach(([key, action]) => {
      const chip = document.createElement('div');
      chip.className = 'kb-chip';

      // Touche affichée comme <kbd>
      const keySpan = document.createElement('span');
      keySpan.className = 'kb-chip-key';
      keySpan.textContent = comboLabel(key);

      // Flèche
      const arrow = document.createElement('span');
      arrow.className = 'kb-chip-arrow';
      arrow.textContent = '→';

      // Action
      const actionSpan = document.createElement('span');
      actionSpan.className = 'kb-chip-action';
      actionSpan.textContent = action;

      // Boutons ops
      const ops = document.createElement('div');
      ops.className = 'kb-chip-ops';

      const editB = document.createElement('button');
      editB.innerHTML = '<span class="material-symbols-outlined" style="font-size:16px">edit</span>';
      editB.type = 'button'; editB.className = 'ghost';
      editB.title = 'Modifier';
      editB.addEventListener('click', () => editBinding(key, action));

      const delB = document.createElement('button');
      delB.innerHTML = '<span class="material-symbols-outlined" style="font-size:16px">delete</span>';
      delB.type = 'button'; delB.className = 'ghost';
      delB.title = 'Supprimer';
      delB.style.color = 'var(--danger)';
      delB.addEventListener('click', () => deleteBinding(key));

      ops.appendChild(editB);
      ops.appendChild(delB);
      chip.appendChild(keySpan);
      chip.appendChild(arrow);
      chip.appendChild(actionSpan);
      chip.appendChild(ops);
      bindingsListEl.appendChild(chip);
    });
  } catch { setStatus('Erreur de chargement', 'err'); }
}

Promise.all([loadInitialSettings(), buildActionOptions().then(loadBindings)])
  .finally(() => window.__viewReady && window.__viewReady());
