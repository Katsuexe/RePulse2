// Snippet chargé synchroniquement en tête de <head> : applique le thème
// stocké localement AVANT le 1er rendu, pour éviter tout flash de thème
// clair sur un utilisateur qui a choisi le sombre (ou l'inverse).
// Défaut : "dark" (aligné avec le seed serveur, cf. AppDatabase.SettingTheme).
(function () {
  try {
    var stored = localStorage.getItem('webostv:theme');
    var theme = (stored === 'light' || stored === 'auto' || stored === 'dark') ? stored : 'dark';
    document.documentElement.setAttribute('data-theme', theme);
  } catch (e) {
    document.documentElement.setAttribute('data-theme', 'dark');
  }
})();
