// Vue Paramètres : réglages Souris (sensibilité/scroll/inversion) + CRUD des
// mappings clavier -> bouton TV (section "Touches", ex-keybindings.js).
// Les actions TV (ex-BUTTON_GROUPS) sont désormais chargées depuis la base
// via /api/tv-actions, plus de dictionnaire en dur ici.

// ============================================================================
// SOURIS
// ============================================================================
// Les <input type="range"> HTML "snappent" nativement à leur `step` : on se
// contente de configurer min/max/step depuis les bornes serveur (source
// unique de vérité, cf. AppDatabase.Sensitivity*), puis on affiche la valeur
// arrondie à 1 décimale (ex: 1.87398908 -> "1.9"). L'écriture en base se fait
// sur 'change' (relâchement du drag), pas sur 'input' (pendant le drag), pour
// ne pas spammer l'API à chaque pixel glissé ; le serveur re-clamp de toute
// façon (défense en profondeur, cf. AppDatabase.ClampSensitivity).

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

// Pas et bornes par défaut, écrasés dès la réponse de /api/settings : évite
// un slider "cassé" (min=max=0) si jamais l'appel initial échoue avant que
// l'utilisateur touche quoi que ce soit.
let sensitivityMin = 0.1;
let sensitivityMax = 3.0;
let sensitivityStep = 0.1;

function configureSlider(slider) {
  slider.min = sensitivityMin;
  slider.max = sensitivityMax;
  slider.step = sensitivityStep;
}

function formatSensitivity(value) {
  return Number(value).toFixed(1);
}

async function loadMouseSettings() {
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
  } catch {
    msHintEl.textContent = "Erreur de chargement des réglages souris.";
  }
}

async function saveMouseSensitivity(value) {
  try {
    const res = await apiPost('/api/settings/mouse-sensitivity', { value });
    // Le serveur renvoie la valeur re-clampée/arrondie : on réaligne
    // l'affichage dessus au cas où elle diffère de ce que le slider montrait.
    mouseSlider.value = res.value;
    mouseValueEl.textContent = formatSensitivity(res.value);
  } catch {
    msHintEl.textContent = "Erreur lors de l'enregistrement (sensibilité souris).";
  }
}

async function saveScrollSensitivity(value) {
  try {
    const res = await apiPost('/api/settings/scroll-sensitivity', { value });
    scrollSlider.value = res.value;
    scrollValueEl.textContent = formatSensitivity(res.value);
  } catch {
    msHintEl.textContent = "Erreur lors de l'enregistrement (sensibilité défilement).";
  }
}

async function saveScrollInvert(value) {
  try {
    await apiPost('/api/settings/scroll-invert', { value });
  } catch {
    msHintEl.textContent = "Erreur lors de l'enregistrement (inversion défilement).";
  }
}

// Affichage en direct pendant le drag (léger, pas d'appel réseau) ; l'écriture
// en base n'a lieu qu'au relâchement (évènement 'change').
mouseSlider.addEventListener('input', () => {
  mouseValueEl.textContent = formatSensitivity(mouseSlider.value);
});
mouseSlider.addEventListener('change', () => saveMouseSensitivity(Number(mouseSlider.value)));

scrollSlider.addEventListener('input', () => {
  scrollValueEl.textContent = formatSensitivity(scrollSlider.value);
});
scrollSlider.addEventListener('change', () => saveScrollSensitivity(Number(scrollSlider.value)));

scrollInvertEl.addEventListener('change', () => saveScrollInvert(scrollInvertEl.checked));

function clampStep(value) {
  return Math.min(sensitivityMax, Math.max(sensitivityMin, Math.round(value / sensitivityStep) * sensitivityStep));
}

mouseMinusBtn.addEventListener('click', () => saveMouseSensitivity(clampStep(Number(mouseSlider.value) - sensitivityStep)));
mousePlusBtn.addEventListener('click', () => saveMouseSensitivity(clampStep(Number(mouseSlider.value) + sensitivityStep)));
scrollMinusBtn.addEventListener('click', () => saveScrollSensitivity(clampStep(Number(scrollSlider.value) - sensitivityStep)));
scrollPlusBtn.addEventListener('click', () => saveScrollSensitivity(clampStep(Number(scrollSlider.value) + sensitivityStep)));

loadMouseSettings();

// ============================================================================
// TOUCHES (ex-keybindings.js)
// ============================================================================
// CRUD des mappings clavier -> bouton TV. Utilise les endpoints déjà existants
// /api/keybindings (GET/POST/DELETE). La liste des actions vient maintenant de
// /api/tv-actions (table `tv_actions` en base, ex-BUTTON_GROUPS en dur ici).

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
    const groups = await apiGet('/api/tv-actions'); // [{ group, actions: [...] }, ...]
    groups.forEach(({ group, actions }) => {
      const optgroup = document.createElement('optgroup');
      optgroup.label = group;
      actions.forEach(name => {
        const opt = document.createElement('option');
        opt.value = name;
        opt.textContent = name;
        optgroup.appendChild(opt);
      });
      actionEl.appendChild(optgroup);
    });
  } catch {
    hintEl.textContent = "Erreur de chargement des actions TV.";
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
    const res = await fetch(`/api/keybindings/${encodeURIComponent(key)}`, { method: 'DELETE' });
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

buildActionOptions().then(loadBindings);
