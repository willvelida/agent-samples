// Theme switch for the velida-8bit kit: toggles data-theme on <html> and remembers the choice.
(function () {
  var root = document.documentElement;
  var saved = localStorage.getItem('crc-theme');
  if (saved === 'light' || saved === 'dark') root.setAttribute('data-theme', saved);
  document.addEventListener('click', function (e) {
    if (!e.target.closest || !e.target.closest('#theme-switch')) return;
    var current = root.getAttribute('data-theme') || (matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light');
    var next = current === 'dark' ? 'light' : 'dark';
    root.setAttribute('data-theme', next);
    localStorage.setItem('crc-theme', next);
  });
  // Skip link: Blazor intercepts link clicks, and on pages other than / it would navigate to /#main.
  // This handler runs in the capture phase, before Blazor's handler. When the target exists, it cancels
  // Blazor's handling of the link (Blazor skips clicks whose default is already prevented), then moves focus
  // to the target, so the next Tab starts inside <main>. Modified and non-primary clicks keep their default.
  document.addEventListener('click', function (e) {
    if (e.button !== 0 || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey) return;
    var link = e.target.closest && e.target.closest('a.crc-skip');
    if (!link) return;
    var target = document.getElementById(link.hash.slice(1));
    if (!target) return;
    e.preventDefault();
    target.focus();
  }, true);
})();
