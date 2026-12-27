mergeInto(LibraryManager.library, {
  ApexHideLoading: function () {
    var el = document.querySelector("#apex-loading");
    if (el) el.style.display = "none";
    if (window.__apexWatchdog) clearInterval(window.__apexWatchdog);
  },
  ApexSetLoading: function (textPtr) {
    var tip = document.querySelector("#apex-tip");
    if (tip) tip.textContent = UTF8ToString(textPtr);
    var pct = document.querySelector("#apex-pct");
    if (pct) pct.textContent = "Menyiapkan motor...";
  }
});
