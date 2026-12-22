// Chat page: Enter sends, and the page follows new messages until the reader scrolls up.
// The listeners are on document, so they still work after Blazor replaces the page's elements.
(function () {
  var following = false;
  // After a send or an approval decision, the page goes to the end once even if that means scrolling up. The chat can
  // be above the window then, and the browser keeps what's in view still while text grows above it. New text comes
  // within a round trip, so this time limit means a send the server refuses can't move the reader later.
  var goToEndUntil = 0;
  // Where the page was scrolled to, and overflow() there, when last looked at.
  var lastY = 0, lastBy = 0;
  function pinned(composer) { return getComputedStyle(composer).position === 'sticky'; }
  // How far the end of the chat is below the window. A composer that isn't pinned can be taller than the
  // window, so the end is then just under the message box, which keeps the newest message on screen.
  function overflow() {
    var composer = document.querySelector('.crc-composer');
    if (!composer) return Infinity;
    var bottom = pinned(composer)
      ? document.getElementById('chat').getBoundingClientRect().bottom
      : document.getElementById('message').getBoundingClientRect().bottom + 16;
    return bottom - document.documentElement.clientHeight;
  }
  function remember() {
    lastY = scrollY;
    lastBy = overflow();
  }
  function follow() {
    following = true;
    goToEndUntil = performance.now() + 5000;
    remember();
  }
  // Scrolling the end out of view stops following, and scrolling down to it resumes. Two upward moves aren't the
  // reader leaving: a page that got shorter, where the end is in view now, and focus going up to the message box
  // on a small screen, where the end was still in view until new text arrived.
  function track(by) {
    var up = lastY - scrollY;
    if (up > 0 && by > 0 && lastBy + up > 0) {
      following = false;
      goToEndUntil = 0;
    } else if (up < 0 && by < 8) following = true;
    remember();
  }
  // Tells app.css how much of the window a pinned composer covers, then keeps up with the end of the chat.
  function update() {
    var composer = document.querySelector('.crc-composer');
    if (!composer) return;
    var height = pinned(composer) ? composer.offsetHeight : 0;
    document.documentElement.style.setProperty('--crc-composer-h', height + 'px');
    var by = overflow();
    // New text can arrive before the browser reports the reader's scroll.
    track(by);
    if (!following || (by <= 0 && performance.now() > goToEndUntil)) return;
    goToEndUntil = 0;
    scrollBy({ top: by, behavior: 'instant' });
    remember();
  }
  document.addEventListener('keydown', function (e) {
    if (e.key !== 'Enter' || e.shiftKey || e.ctrlKey || e.altKey || e.metaKey) return;
    // Enter that confirms an input method's text isn't a send. Some browsers report it only as key code 229.
    if (e.isComposing || e.keyCode === 229) return;
    if (!e.target.closest) return;
    // Enter on a toggle would submit the form with that defence still off.
    if (e.target.closest('.crc-composer input')) { e.preventDefault(); return; }
    var box = e.target.closest('textarea[data-enter-sends]');
    if (!box) return;
    e.preventDefault();
    var send = box.form.querySelector('button[type="submit"]');
    if (!e.repeat && !send.disabled) box.form.requestSubmit(send);
  });
  addEventListener('scroll', function () { track(overflow()); }, { passive: true });
  document.addEventListener('submit', function (e) {
    // The page ignores an empty message, so that isn't a send.
    if (e.target.closest('#chat') && document.getElementById('message').value.trim()) follow();
  }, true);
  document.addEventListener('click', function (e) {
    if (e.target.closest && e.target.closest('[data-follow]')) follow();
  }, true);
  new MutationObserver(update).observe(document, { childList: true, subtree: true, characterData: true });
  // Typed lines and a new window size change the composer without changing the DOM.
  document.addEventListener('input', update);
  addEventListener('resize', update);
})();
