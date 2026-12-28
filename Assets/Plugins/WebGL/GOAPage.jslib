// Small calls from the game to the page around it (WebGL only).
mergeInto(LibraryManager.library, {
  // a full-screen panel (Web of History, menus, dialogs) is open: the page hides its own buttons so they never cover a close X
  GOA_SetOverlay: function (open) {
    if (typeof window.goaOverlay === "function") window.goaOverlay(!!open);
  },

  // Unity leaves its sound running when the page is hidden, so that a phone goes on playing the music behind other apps
  GOA_Sound: function (on) {
    if (typeof WEBAudio === "undefined" || !WEBAudio.audioContext) return;
    if (on) WEBAudio.audioContext.resume(); else WEBAudio.audioContext.suspend();
  }
});
