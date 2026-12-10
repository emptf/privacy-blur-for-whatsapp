// Service worker: apenas o atalho de bloqueio total. Sem rede, sem abas, sem histórico.
'use strict';

const DEFAULT_LOCK = false;

chrome.commands.onCommand.addListener(async (command) => {
  if (command !== 'toggle-lock') return;
  const { lockAll = DEFAULT_LOCK } = await chrome.storage.local.get('lockAll');
  await chrome.storage.local.set({ lockAll: !lockAll });
  await chrome.action.setBadgeText({ text: !lockAll ? 'LOCK' : '' });
  await chrome.action.setBadgeBackgroundColor({ color: '#d03a2f' });
});

// Mantém a porta do content script aberta para que ele perceba quando a extensão for desativada.
chrome.runtime.onConnect.addListener((port) => {
  if (port.name !== 'wpb-alive') port.disconnect();
});

chrome.runtime.onStartup.addListener(async () => {
  const { lockAll = DEFAULT_LOCK } = await chrome.storage.local.get('lockAll');
  await chrome.action.setBadgeText({ text: lockAll ? 'LOCK' : '' });
});
