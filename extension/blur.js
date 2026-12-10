// Geração do CSS de blur — porta fiel de BlurCssBuilder (src/WhatsAppPrivacyBlur.Core/BlurCss.cs).
// Compartilhado entre content script e popup. Não lê nada da página.
'use strict';

globalThis.WPB = globalThis.WPB || {};

WPB.STYLE_ID = 'wa-privacy-blur-style';

WPB.DEFAULTS = Object.freeze({
  protectionEnabled: true,
  blurMessages: true,
  blurChatPreviews: true,
  blurContactNames: true,
  blurImages: true,
  blurAvatars: true,
  lockAll: false,
  blurPx: 5,
});

// Categoria do selectors.json → chave de configuração.
WPB.CATEGORY_KEYS = Object.freeze({
  messages: 'blurMessages',
  chatPreviews: 'blurChatPreviews',
  contactNames: 'blurContactNames',
  images: 'blurImages',
  avatars: 'blurAvatars',
});

WPB.normalize = (s) => {
  const out = { ...WPB.DEFAULTS, ...(s || {}) };
  const px = Number(out.blurPx);
  out.blurPx = Math.min(30, Math.max(1, Number.isFinite(px) ? Math.round(px) : WPB.DEFAULTS.blurPx));
  return out;
};

WPB.rules = (map) => {
  const list = [];
  for (const [cat, key] of Object.entries(WPB.CATEGORY_KEYS))
    for (const r of (map.categories[cat] || []))
      list.push({
        cat, key,
        blur: r.target ? `${r.scope} ${r.target}` : r.scope,
        reveal: r.target ? `${r.scope}:hover ${r.target}` : `${r.scope}:hover`,
      });
  return list;
};

WPB.buildCss = (map, settings) => {
  const s = WPB.normalize(settings);
  if (!s.protectionEnabled) return '';
  const active = WPB.rules(map).filter((r) => s[r.key]);
  if (active.length === 0) return '';
  const blur = active.map((r) => r.blur);
  const reveal = active.map((r) => r.reveal);
  let css = '/* Privacy Blur for WhatsApp Web */\n';
  // :is() assume a maior especificidade da lista; a de revelação tem sempre +1 (:hover), então vence.
  css += `:is(${blur.join(',\n')}){filter:blur(${s.blurPx}px) !important;transition:filter 120ms ease}\n`;
  if (!s.lockAll) css += `:is(${reveal.join(',\n')}){filter:none !important}\n`;
  css += `@media (prefers-reduced-motion: reduce){:is(${blur.join(',')}){transition:none !important}}\n`;
  return css;
};
