const discoverBtn = document.getElementById('discoverBtn');
const discoverStatusEl = document.getElementById('discoverStatus');
const tvResultsEl = document.getElementById('tvResults');
const tvListEl = document.getElementById('tvList');
const hostInput = document.getElementById('host');
const connectBtn = document.getElementById('connectBtn');
const connectStatusEl = document.getElementById('connectStatus');
const secureCheckbox = document.getElementById('secure');

// Si on est déjà connecté (retour depuis remote.html via "Déconnecter" par ex.,
// ou onglet resté ouvert), pré-remplit le champ avec la TV courante.
(async () => {
  try {
    const status = await getStatus();
    if (status.connected && status.host) {
      hostInput.value = status.host;
      connectStatusEl.textContent = `Déjà connecté à ${status.host}. Reconnecte-toi ou va directement à la télécommande.`;
    }
  } catch { /* pas grave, l'utilisateur peut connecter manuellement */ }
})();

async function discoverTvs() {
  discoverBtn.classList.add('loading');
  discoverBtn.textContent = '🔍 Recherche en cours...';
  discoverStatusEl.textContent = 'Recherche des TV sur le réseau (quelques secondes)...';
  tvResultsEl.innerHTML = '';
  tvListEl.innerHTML = '';

  try {
    const hosts = await apiGet('/api/discover');

    if (hosts.length === 0) {
      discoverStatusEl.textContent = "Aucune TV trouvée. Vérifie qu'elle est allumée et sur le même réseau, ou saisis l'IP manuellement ci-dessous.";
      return;
    }

    discoverStatusEl.textContent = `${hosts.length} TV trouvée(s) — clique pour sélectionner :`;

    hosts.forEach(host => {
      const chip = document.createElement('button');
      chip.type = 'button';
      chip.className = 'tv-chip';
      chip.textContent = host;
      chip.addEventListener('click', () => {
        hostInput.value = host;
        document.querySelectorAll('.tv-chip').forEach(c => c.classList.remove('selected'));
        chip.classList.add('selected');
      });
      tvResultsEl.appendChild(chip);

      const opt = document.createElement('option');
      opt.value = host;
      tvListEl.appendChild(opt);
    });

    if (hosts.length === 1) {
      hostInput.value = hosts[0];
    }
  } catch (err) {
    discoverStatusEl.textContent = 'Erreur de découverte : ' + err.message;
  } finally {
    discoverBtn.classList.remove('loading');
    discoverBtn.textContent = '🔍 Rechercher sur le réseau';
  }
}

discoverBtn.addEventListener('click', discoverTvs);

connectBtn.addEventListener('click', async () => {
  const host = hostInput.value.trim();
  if (!host) {
    connectStatusEl.textContent = "Renseigne l'IP de la TV (ou lance la recherche ci-dessus).";
    return;
  }

  connectBtn.disabled = true;
  connectStatusEl.textContent = 'Connexion en cours... (accepte sur la TV si une popup apparaît)';

  try {
    await apiPost('/api/connect', { host, secure: secureCheckbox.checked });
    connectStatusEl.textContent = 'Connecté ! Ouverture de la télécommande...';
    window.location.href = 'remote.html';
  } catch (err) {
    connectStatusEl.textContent = 'Échec : ' + err.message;
    connectBtn.disabled = false;
  }
});

hostInput.addEventListener('keydown', (e) => {
  if (e.key === 'Enter') connectBtn.click();
});
