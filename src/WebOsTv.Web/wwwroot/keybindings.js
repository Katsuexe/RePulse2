// CRUD des mappings clavier -> bouton TV. Utilise les endpoints déjà existants
// /api/keybindings (GET/POST/DELETE) — aucun changement API requis ici.
// La liste des boutons vient de webOS-ssap-reference.md (socket pointeur).

const BUTTON_GROUPS = {
  'Directionnel': ['LEFT', 'RIGHT', 'UP', 'DOWN'],
  'Couleurs': ['RED', 'GREEN', 'YELLOW', 'BLUE'],
  'Chaîne / Volume': ['CHANNELUP', 'CHANNELDOWN', 'VOLUMEUP', 'VOLUMEDOWN', 'MUTE'],
  'Lecture média': ['PLAY', 'PAUSE', 'STOP', 'REWIND', 'FASTFORWARD'],
  'Navigation': ['BACK', 'EXIT', 'ENTER', 'HOME', 'MENU', 'QMENU'],
  'Streaming': ['AMAZON', 'NETFLIX'],
  'Affichage': ['3D_MODE', 'ASPECT_RATIO', 'LIVE_ZOOM', 'MAGNIFIER_ZOOM'],
  'Accessibilité': ['AD', 'CC', 'SAP'],
  'TV en direct': ['DASH', 'GUIDE', 'LIST', 'PROGRAM'],
  'Tableau de bord': ['INPUT_HUB', 'MYAPPS', 'RECENT'],
  'Divers': ['POWER', 'INFO', 'RECORD', 'SCREEN_REMOTE', 'TELETEXT'],
  'Numérique': ['0', '1', '2', '3', '4', '5', '6', '7', '8', '9', 'ASTERISK'],
  'Texte': ['TEXTOPTION'],
};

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

function buildActionOptions() {
  actionEl.innerHTML = '';
  for (const [group, names] of Object.entries(BUTTON_GROUPS)) {
    const optgroup = document.createElement('optgroup');
    optgroup.label = group;
    names.forEach(name => {
      const opt = document.createElement('option');
      opt.value = name;
      opt.textContent = name;
      optgroup.appendChild(opt);
    });
    actionEl.appendChild(optgroup);
  }
  const custom = document.createElement('option');
  custom.value = '__custom__';
  custom.textContent = 'Personnalisé…';
  actionEl.appendChild(custom);
}

actionEl.addEventListener('change', () => {
  customWrap.style.display = actionEl.value === '__custom__' ? 'flex' : 'none';
});

function keyLabel(key) {
  return comboLabel(key);
}

let capturing = false;
captureBtn.addEventListener('click', () => {
  if (capturing) return;
  capturing = true;
  captureBtn.textContent = 'Appuie sur une touche (ou une combinaison)…';
  const onKey = (e) => {
    e.preventDefault();
    // Une touche modificatrice pressée seule (Alt, Ctrl, Shift, Meta) n'est
    // pas encore une combinaison exploitable : on attend la touche
    // "de base" qui l'accompagne pour capturer l'ensemble d'un coup
    // (ex: Alt+h), plutôt que de capturer juste "Alt".
    if (['Control', 'Alt', 'Shift', 'Meta'].includes(e.key)) return;
    keyEl.value = comboFromEvent(e);
    capturing = false;
    captureBtn.textContent = 'Capturer';
    window.removeEventListener('keydown', onKey, true);
  };
  window.addEventListener('keydown', onKey, true);
});

function resetForm() {
  keyEl.value = '';
  actionEl.selectedIndex = 0;
  customWrap.style.display = 'none';
  customEl.value = '';
  hintEl.textContent = '';
}
resetBtn.addEventListener('click', resetForm);

saveBtn.addEventListener('click', async () => {
  const key = keyEl.value;
  const action = actionEl.value === '__custom__' ? customEl.value.trim().toUpperCase() : actionEl.value;
  if (!key) { hintEl.textContent = "Capture une touche avant d'enregistrer."; return; }
  if (!action) { hintEl.textContent = 'Choisis ou saisis une action.'; return; }
  try {
    await apiPost('/api/keybindings', { key, action });
    resetForm();
    await loadBindings();
  } catch {
    hintEl.textContent = "Erreur lors de l'enregistrement.";
  }
});

async function deleteBinding(key) {
  if (!confirm(`Supprimer le mapping pour "${keyLabel(key)}" ?`)) return;
  try {
    const res = await fetch(apiUrl(`/api/keybindings/${encodeURIComponent(key)}`), { method: 'DELETE' });
    if (!res.ok) throw new Error(await res.text());
    await loadBindings();
  } catch {
    setStatus('Erreur suppression', 'err');
  }
}

function editBinding(key, action) {
  keyEl.value = key;
  const known = actionEl.querySelector(`option[value="${CSS.escape(action)}"]`);
  if (known) {
    actionEl.value = action;
    customWrap.style.display = 'none';
  } else {
    actionEl.value = '__custom__';
    customEl.value = action;
    customWrap.style.display = 'flex';
  }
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

      const tdKey = document.createElement('td');
      tdKey.textContent = keyLabel(key);

      const tdAction = document.createElement('td');
      tdAction.textContent = action;

      const tdOps = document.createElement('td');
      const editB = document.createElement('button');
      editB.textContent = 'Modifier';
      editB.type = 'button';
      editB.className = 'ghost';
      editB.addEventListener('click', () => editBinding(key, action));

      const delB = document.createElement('button');
      delB.textContent = 'Supprimer';
      delB.type = 'button';
      delB.className = 'ghost';
      delB.addEventListener('click', () => deleteBinding(key));

      tdOps.appendChild(editB);
      tdOps.appendChild(delB);

      tr.appendChild(tdKey);
      tr.appendChild(tdAction);
      tr.appendChild(tdOps);
      tableBody.appendChild(tr);
    });
  } catch {
    setStatus('Erreur de chargement', 'err');
  }
}

buildActionOptions();
loadBindings();
