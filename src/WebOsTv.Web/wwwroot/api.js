// Petit helper partagé pour appeler l'API du serveur WebOsTv.Web.
// Adresse du serveur : vide = même origine (navigateur servi par le serveur).
// Une application Android embarquant ces pages la renseigne une fois.
const API_BASE_KEY = 'repulse:apiBase';
function getApiBase() {
  try { return localStorage.getItem(API_BASE_KEY) || ''; } catch { return ''; }
}
function setApiBase(url) {
  const value = url.trim().replace(/\/+$/, '');
  if (value && !/^https?:\/\//i.test(value)) throw new Error('L’adresse doit commencer par http://');
  localStorage.setItem(API_BASE_KEY, value);
}
function apiUrl(path) { return getApiBase() + path; }

async function apiGet(path) {
  const res = await fetch(apiUrl(path));
  if (!res.ok) throw new Error(await res.text().catch(() => res.statusText));
  return res.json();
}

async function apiPost(path, body) {
  const res = await fetch(apiUrl(path), {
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

async function getStatus() {
  return apiGet('/api/status');
}

// --- SSE (Server-Sent Events) pour le statut en temps réel -----------
const evtSource = new EventSource(apiUrl('/api/events'));
evtSource.onmessage = (e) => {
  try {
    const status = JSON.parse(e.data);
    window.dispatchEvent(new CustomEvent('tv-status', { detail: status }));
  } catch (err) {
    console.error("Erreur parsing SSE :", err);
  }
};
evtSource.onerror = () => {
  // En cas de perte de connexion, EventSource tente de se reconnecter
  // automatiquement. On peut signaler une déconnexion locale en attendant.
  window.dispatchEvent(new CustomEvent('tv-status', { detail: { connected: false } }));
};

// --- Combinaisons de touches (partagé entre remote.js et settings.js) --
// Format canonique stocké en base : modificateurs dans l'ordre fixe
// Ctrl+Alt+Shift+Meta, suivis de la touche (minuscule pour les lettres afin
// que Shift+a et a restent la même touche "a" — seule la présence du
// modificateur Shift dans le préfixe distingue les deux combinaisons).
function comboFromEvent(e) {
  const parts = [];
  if (e.ctrlKey) parts.push('Ctrl');
  if (e.metaKey) parts.push('Meta');
  
  let key = e.key;
  if (key.length === 1 && key !== ' ') {
    const isLetter = key.toLowerCase() !== key.toUpperCase();
    if (isLetter) {
      if (e.altKey) parts.push('Alt');
      if (e.shiftKey) parts.push('Shift');
      key = key.toLowerCase();
    }
    // Pour les symboles et chiffres (isLetter == false), on ignore délibérément
    // Shift et Alt. Sur beaucoup de claviers (comme AZERTY), ces caractères
    // nécessitent Shift (ex: Shift+& pour 1) ou AltGr. En ignorant ces modificateurs,
    // on unifie la touche : mapper "+" avec Shift+= ou avec le pavé numérique 
    // produira toujours juste "+".
  } else {
    if (e.altKey) parts.push('Alt');
    if (e.shiftKey) parts.push('Shift');
  }
  
  parts.push(key);
  return parts.join('+');
}

const COMBO_BASE_LABELS = {
  ' ': 'Espace', 'ArrowLeft': '← Flèche gauche', 'ArrowRight': '→ Flèche droite',
  'ArrowUp': '↑ Flèche haut', 'ArrowDown': '↓ Flèche bas', 'Enter': 'Entrée',
  'Escape': 'Échap', 'Backspace': 'Retour arrière', 'Delete': 'Suppr',
  'PageUp': 'Page précédente', 'PageDown': 'Page suivante',
};

function comboLabel(combo) {
  const segments = combo.split('+');
  const base = segments.pop();
  const baseLabel = COMBO_BASE_LABELS[base] || (base.length === 1 ? base.toUpperCase() : base);
  return segments.length ? `${segments.join('+')}+${baseLabel}` : baseLabel;
}
