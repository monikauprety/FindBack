// Applies the light/dark choice made with the masthead button before the page paints (see src/lib/theme.ts).
// A separate file because the Content-Security-Policy allows no inline scripts.
try {
  var t = localStorage.getItem('findback-theme');
  if (t === 'light' || t === 'dark') document.documentElement.setAttribute('data-theme', t);
} catch (e) {
  /* storage blocked: follow the system setting */
}
