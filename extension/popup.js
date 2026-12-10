'use strict';

const $ = (s) => document.querySelectorAll(s);
const statusEl = document.getElementById('status');
const LABELS = { messages: 'mensagens', chatPreviews: 'prévias', contactNames: 'nomes', images: 'imagens', avatars: 'fotos' };

async function load() {
  const s = WPB.normalize(await chrome.storage.local.get(WPB.DEFAULTS));
  for (const el of $('[data-key]')) {
    const k = el.dataset.key;
    if (el.type === 'checkbox') el.checked = !!s[k]; else el.value = s[k];
  }
  document.getElementById('px').textContent = `${s.blurPx}px`;
  for (const el of $('.sub input')) el.disabled = !s.protectionEnabled;
}

for (const el of $('[data-key]')) {
  el.addEventListener('input', async () => {
    const k = el.dataset.key;
    await chrome.storage.local.set({ [k]: el.type === 'checkbox' ? el.checked : Number(el.value) });
    await load();
    setTimeout(refreshStatus, 250);
  });
}

// "Protegido" só quando o content script confirma o <style> e elementos realmente desfocados.
async function refreshStatus() {
  const s = WPB.normalize(await chrome.storage.local.get(WPB.DEFAULTS));
  const [tab] = await chrome.tabs.query({ active: true, currentWindow: true });
  let st = null;
  try { st = tab?.id ? await chrome.tabs.sendMessage(tab.id, { type: 'wpb-status' }) : null; } catch { st = null; }

  statusEl.className = '';
  if (!st) { statusEl.textContent = 'Abra o WhatsApp Web (ou o app instalado) nesta janela.'; return; }
  if (!s.protectionEnabled) { statusEl.textContent = 'Proteção desativada.'; return; }
  if (!st.applied) { statusEl.className = 'warn'; statusEl.textContent = 'Estilo não aplicado; recarregue a página.'; return; }

  const parts = Object.entries(st.counts).filter(([, c]) => c.matched > 0).map(([k, c]) => `${LABELS[k]} ${c.blurred}/${c.matched}`);
  const allOk = Object.entries(st.counts).every(([cat, c]) => !s[WPB.CATEGORY_KEYS[cat]] || c.blurred === c.matched);
  statusEl.className = allOk ? 'ok' : 'warn';
  statusEl.textContent = `${s.lockAll ? 'Protegido (bloqueio total)' : 'Protegido'} — ${parts.join(', ') || 'nenhum conteúdo na tela'}`;
}

chrome.commands.getAll().then((cmds) => {
  const c = cmds.find((x) => x.name === 'toggle-lock');
  document.getElementById('shortcut').textContent = c?.shortcut
    ? `Atalho do bloqueio total: ${c.shortcut} (altere em chrome://extensions/shortcuts)`
    : 'Defina um atalho em chrome://extensions/shortcuts';
});

load().then(refreshStatus);
