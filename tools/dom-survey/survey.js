// Levantamento ESTRUTURAL do DOM do WhatsApp. Nunca retorna texto, nomes, URLs, data-id,
// aria-label, title ou src: somente tags, atributos técnicos sanitizados, classes legíveis e contagens.
// Uso: a variável global __survey_phase (string) escolhe o que retornar.
(() => {
  const SAFE = /^[A-Za-z][A-Za-z0-9_-]{0,60}$/;
  // Redige qualquer coisa com cara de identificador: 4+ dígitos seguidos ou 8+ caracteres hexadecimais seguidos.
  const safe = v => v == null ? v : (SAFE.test(v) && !/\d{4,}/.test(v) && !/[0-9A-Fa-f]{8,}/.test(v) ? v : '<redacted>');
  const inc = (m, k) => { m[k] = (m[k] || 0) + 1; };
  const hist = (root, attr) => {
    const m = {};
    root.querySelectorAll(`[${attr}]`).forEach(e => inc(m, safe(e.getAttribute(attr))));
    return m;
  };
  const classTokens = el => [...el.classList].filter(c => /^[a-z]+(-[a-z0-9]+)+$/.test(c) && !/\d{4,}/.test(c));
  const SAFE_ATTRS = ['id', 'role', 'data-testid', 'data-icon', 'data-tab', 'tabindex', 'contenteditable', 'aria-selected', 'aria-haspopup', 'aria-expanded'];
  const FLAG_ATTRS = ['aria-label', 'title', 'data-id', 'data-pre-plain-text', 'src', 'href', 'alt', 'aria-labelledby', 'style'];
  const describe = el => {
    const d = { t: el.tagName.toLowerCase() };
    for (const a of SAFE_ATTRS) { const v = el.getAttribute(a); if (v !== null) d[a] = safe(v); }
    const flags = FLAG_ATTRS.filter(a => el.hasAttribute(a)); if (flags.length) d.has = flags;
    const c = classTokens(el); if (c.length) d.cls = c;
    if ([...el.childNodes].some(n => n.nodeType === 3 && n.textContent.trim())) d.text = 1;
    return d;
  };
  const skel = (el, depth, maxKids) => {
    const d = describe(el);
    if (depth > 0 && el.children.length) {
      d.k = [...el.children].slice(0, maxKids).map(c => skel(c, depth - 1, maxKids));
      if (el.children.length > maxKids) d.more = el.children.length - maxKids;
    }
    return d;
  };
  const count = (sel, root = document) => { try { return root.querySelectorAll(sel).length; } catch { return 'invalid'; } };

  const phase = globalThis.__survey_phase || 'overview';
  const main = document.getElementById('main');
  const side = document.getElementById('pane-side');

  if (phase === 'overview') {
    return {
      ids: [...document.querySelectorAll('[id]')].map(e => safe(e.id)).filter((v, i, a) => a.indexOf(v) === i).slice(0, 80),
      hasMain: !!main, hasPaneSide: !!side,
      roles: hist(document, 'role'),
      testids: hist(document, 'data-testid'),
      icons: hist(document, 'data-icon'),
      tabs: hist(document, 'data-tab'),
      counts: {
        dataId: count('[data-id]'), prePlain: count('[data-pre-plain-text]'),
        img: count('img'), imgMain: main ? count('img', main) : 0, imgSide: side ? count('img', side) : 0,
        ariaLabel: count('[aria-label]'), title: count('[title]'),
        listitemSide: side ? count('[role="listitem"]', side) : 0, rowSide: side ? count('[role="row"]', side) : 0,
        rowMain: main ? count('[role="row"]', main) : 0,
      },
      classTokens: (() => { const m = {}; document.querySelectorAll('*').forEach(e => classTokens(e).forEach(c => inc(m, c))); return m; })(),
    };
  }
  if (phase === 'side-row') {
    const row = side && (side.querySelector('[role="listitem"]') || side.querySelector('[role="row"]'));
    return row ? skel(row, 14, 6) : null;
  }
  if (phase === 'main-header') {
    const h = main && main.querySelector('header');
    return h ? skel(h, 12, 6) : null;
  }
  if (phase === 'message') {
    const all = main ? [...main.querySelectorAll('[data-id]')] : [];
    const pick = all.find(e => e.querySelector('[data-pre-plain-text]')) || all[0];
    return pick ? { total: all.length, sample: skel(pick, 16, 6) } : null;
  }
  if (phase === 'message-img') {
    const all = main ? [...main.querySelectorAll('[data-id]')] : [];
    const pick = all.find(e => e.querySelector('img') && !e.querySelector('[data-pre-plain-text]'));
    return pick ? skel(pick, 16, 6) : null;
  }
  if (phase === 'skel') {
    // __survey_selectors = [selector, índice?]: esqueleto estrutural do N-ésimo elemento.
    const [sel, idx] = globalThis.__survey_selectors || [];
    const el = document.querySelectorAll(sel)[Number(idx || 0)];
    return el ? skel(el, 12, 6) : null;
  }
  if (phase === 'paths') {
    // __survey_selectors = [ancestorSelector, descendantSelector]: histograma dos caminhos estruturais
    // (tag:índice/total) do ancestral até o descendente. Sem conteúdo.
    const [anc, desc] = globalThis.__survey_selectors || [];
    const m = {};
    document.querySelectorAll(anc).forEach(a => {
      const d = a.querySelector(desc);
      if (!d) { inc(m, '(nenhum)'); return; }
      const parts = [];
      for (let e = d; e && e !== a; e = e.parentElement) {
        const p = e.parentElement;
        const tid = e.getAttribute('data-testid');
        parts.unshift(`${e.tagName.toLowerCase()}${tid ? '[' + safe(tid) + ']' : ''}:${[...p.children].indexOf(e) + 1}/${p.children.length}`);
      }
      inc(m, parts.join(' > '));
    });
    return m;
  }
  if (phase === 'test') {
    // Testa seletores candidatos: retorna só contagens.
    const sels = globalThis.__survey_selectors || [];
    return Object.fromEntries(sels.map(s => [s, count(s)]));
  }
  return { error: 'fase desconhecida' };
})()
