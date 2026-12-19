// Small calls from the game to the page around it (WebGL only).
mergeInto(LibraryManager.library, {
  // a full-screen panel (Web of History, menus, dialogs) is open: the page hides its own buttons so they never cover a close X
  GOA_SetOverlay: function (open) {
    if (typeof window.goaOverlay === "function") window.goaOverlay(!!open);
  }
});
