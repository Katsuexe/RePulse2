// Loader plein écran affiché dès la 1ère frame par un <script> inline dans <head>.
// Masqué par shell.js quand la nav est prête ET la vue a signalé window.__viewReady().
// Ce fichier expose l'API : window.LovLoader.mount() / .hide() / .waitFor(promise).

(function () {
  if (window.LovLoader) return;

  function mount() {
    if (document.getElementById('app-loader')) return;
    const el = document.createElement('div');
    el.id = 'app-loader';
    el.innerHTML =
      '<div class="loader-ring" aria-hidden="true"></div>' +
      '<div class="loader-brand">RePulse</div>';
    // Insertion en tête de <body> dès qu'il existe (peut être appelé avant DOMContentLoaded).
    if (document.body) document.body.appendChild(el);
    else document.addEventListener('DOMContentLoaded', () => document.body.appendChild(el));
  }

  let hidden = false;
  function hide() {
    if (hidden) return;
    hidden = true;
    const el = document.getElementById('app-loader');
    if (!el) return;
    el.classList.add('hidden');
    // Retire complètement du DOM après la transition d'opacité pour ne pas
    // laisser un overlay invisible bloquer d'éventuelles interactions.
    setTimeout(() => el.remove(), 350);
  }

  // Filet de sécurité : au bout de 6s, on masque quoi qu'il arrive, pour éviter
  // qu'un bug côté vue laisse un loader indéfini.
  setTimeout(hide, 6000);

  window.LovLoader = { mount, hide };
  mount();
})();
