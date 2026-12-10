// Content script (somente https://web.whatsapp.com/*). Mantém um único <style> com o CSS de blur.
// Não lê texto, não observa mutações do conteúdo, não captura teclas e não envia nada para fora.
'use strict';

(() => {
  const map = globalThis.WPB_SELECTORS;
  let settings = WPB.normalize();

  const parent = () => document.head || document.documentElement;

  function apply() {
    const css = WPB.buildCss(map, settings);
    let el = document.getElementById(WPB.STYLE_ID);
    if (!css) { if (el) el.remove(); return; }
    if (!el) {
      const p = parent();
      if (!p) return; // documento ainda vazio; tentaremos no readystatechange
      el = document.createElement('style');
      el.id = WPB.STYLE_ID;
      p.appendChild(el);
    }
    if (el.textContent !== css) el.textContent = css;
  }

  // Conta elementos por categoria e quantos estão de fato desfocados. Somente números.
  function status() {
    const counts = {};
    for (const r of WPB.rules(map)) {
      const c = counts[r.cat] || (counts[r.cat] = { matched: 0, blurred: 0, set: new Set() });
      try { document.querySelectorAll(r.blur).forEach((e) => c.set.add(e)); } catch { /* seletor inválido */ }
    }
    for (const c of Object.values(counts)) {
      c.matched = c.set.size;
      c.set.forEach((e) => { if ((getComputedStyle(e).filter || '').includes('blur')) c.blurred++; });
      delete c.set;
    }
    return { applied: !!document.getElementById(WPB.STYLE_ID), counts };
  }

  chrome.storage.local.get(WPB.DEFAULTS).then((s) => { settings = WPB.normalize(s); apply(); });
  apply();
  document.addEventListener('readystatechange', apply);

  chrome.storage.onChanged.addListener((changes, area) => {
    if (area !== 'local') return;
    const next = { ...settings };
    for (const [k, v] of Object.entries(changes)) if (k in WPB.DEFAULTS) next[k] = v.newValue;
    settings = WPB.normalize(next);
    apply();
  });

  chrome.runtime.onMessage.addListener((msg, _sender, reply) => {
    if (msg && msg.type === 'wpb-status') { apply(); reply(status()); }
  });

  // Ao desativar/desinstalar a extensão o contexto é invalidado (chrome.runtime.id some): remove o estilo.
  // Desconexões normais (service worker suspenso) mantêm o contexto válido e são ignoradas.
  const watch = () => {
    const port = chrome.runtime.connect({ name: 'wpb-alive' });
    port.onDisconnect.addListener(() => {
      if (!chrome.runtime?.id) document.getElementById(WPB.STYLE_ID)?.remove();
      else setTimeout(watch, 1000);
    });
  };
  watch();
})();
