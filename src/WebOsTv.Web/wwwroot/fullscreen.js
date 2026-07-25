// Plein écran applicatif : RePulse se lance en plein écran par défaut.
// On ne quitte le plein écran que depuis Paramètres (voir settings.html / .js
// et le bouton "Quitter le plein écran" -> RePulseFullscreen.exit()).
//
// Les navigateurs exigent un geste utilisateur pour l'API Fullscreen : on
// tente l'entrée directement au chargement, puis, si refusée, à la toute
// première interaction (clic/touche/touche clavier) sur n'importe quelle page.
// La préférence "désactivé" est mémorisée localement (par appareil) pour ne
// pas ré-imposer le plein écran juste après que l'utilisateur l'ait quitté.

(function () {
  if (window.RePulseFullscreen) return;

  var PREF_KEY = 'webostv:fullscreen-disabled';

  function isDisabled() {
    try { return localStorage.getItem(PREF_KEY) === '1'; } catch (e) { return false; }
  }
  function setDisabled(value) {
    try { localStorage.setItem(PREF_KEY, value ? '1' : '0'); } catch (e) { /* non bloquant */ }
  }

  function isActive() {
    return !!(document.fullscreenElement || document.webkitFullscreenElement || document.msFullscreenElement);
  }

  function enter() {
    if (isActive()) return Promise.resolve();
    var el = document.documentElement;
    var req = el.requestFullscreen || el.webkitRequestFullscreen || el.msRequestFullscreen;
    if (!req) return Promise.resolve();
    try {
      var result = req.call(el);
      return (result && typeof result.catch === 'function') ? result.catch(function () {}) : Promise.resolve();
    } catch (e) { return Promise.resolve(); }
  }

  function exit() {
    setDisabled(true); // ne revient pas tout seul en plein écran après une sortie volontaire
    if (!isActive()) return Promise.resolve();
    var exitFn = document.exitFullscreen || document.webkitExitFullscreen || document.msExitFullscreen;
    if (!exitFn) return Promise.resolve();
    try {
      var result = exitFn.call(document);
      return (result && typeof result.catch === 'function') ? result.catch(function () {}) : Promise.resolve();
    } catch (e) { return Promise.resolve(); }
  }

  function tryAutoEnter() {
    if (isDisabled() || isActive()) return;
    enter();
  }

  // Tentative directe (fonctionne si le contexte de lancement l'autorise,
  // ex : PWA installée / raccourci d'écran d'accueil).
  tryAutoEnter();

  // Sinon, 1ère interaction utilisateur sur la page = geste valide pour l'API.
  function onFirstInteraction() {
    tryAutoEnter();
    document.removeEventListener('pointerdown', onFirstInteraction);
    document.removeEventListener('keydown', onFirstInteraction);
  }
  document.addEventListener('pointerdown', onFirstInteraction, { once: true });
  document.addEventListener('keydown', onFirstInteraction, { once: true });

  // Si l'utilisateur (ou le navigateur, ex: Échap) sort du plein écran sans
  // passer par Paramètres, on retente au prochain geste tant que ce n'est pas
  // désactivé explicitement — cohérent avec "plein écran par défaut".
  document.addEventListener('fullscreenchange', function () {
    if (!isActive() && !isDisabled()) {
      document.addEventListener('pointerdown', onFirstInteraction, { once: true });
      document.addEventListener('keydown', onFirstInteraction, { once: true });
    }
  });

  window.RePulseFullscreen = {
    enter: enter,
    exit: exit,
    isActive: isActive,
    isDisabled: isDisabled,
    setDisabled: setDisabled,
  };
})();
