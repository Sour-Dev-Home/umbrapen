// The page's last resort: says that something went wrong. A file of its own, loaded first and never bundled, so that it
// works when the page's own code doesn't, or didn't even load. It never reads the error.
(() => {
  const panel = document.getElementById("problem");
  let isShown = false;

  const show = () => {
    if (isShown) return;
    isShown = true;
    panel.hidden = false;
    // The page's own way to end an open stroke, if it still works. Otherwise the PC's watchdog lifts the pen, because
    // without its timers the page doesn't repeat the last sample any more.
    window.dispatchEvent(new Event("pagehide"));
    for (let id = setTimeout(() => {}); id > 0; id--) clearInterval(id);
  };

  // While capturing, because a script that can't be loaded tells only its own element.
  window.addEventListener("error", show, true);
  window.addEventListener("unhandledrejection", show);
  // The page prevents a touch's default on the whole document, and with it the click on the button.
  panel.addEventListener("touchstart", (event) => event.stopPropagation());
  document.getElementById("problem-reload").addEventListener("click", () => window.location.reload());
})();
