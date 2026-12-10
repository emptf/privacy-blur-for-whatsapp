# WhatsApp Privacy Blur

**Desfoque seletivo** para o WhatsApp: mensagens, prévias, nomes, imagens e fotos de perfil ficam desfocados
e **só o item sob o mouse é revelado**. Duas formas, com os mesmos seletores e o mesmo CSS:

- **App para Windows 11** — para o **WhatsApp Desktop da Microsoft Store** (este documento).
- **[Extensão para Chrome/Edge](#extensão-para-whatsapp-web-e-pwa-chromeedge)** — para o **WhatsApp Web** e o
  WhatsApp instalado como app (PWA) pelo navegador. Não precisa de porta de depuração nem de administrador.

É estritamente uma camada visual: não lê, não grava e não altera mensagens, recibos de leitura, presença
ou qualquer comportamento da conta. Não atua no WhatsApp Web/PWA do navegador.

> **Leia [docs/SECURITY.md](docs/SECURITY.md) antes de usar.** O funcionamento depende de habilitar a porta
> de depuração local (somente `127.0.0.1`) do WebView2 do WhatsApp.

## Requisitos

- Windows 11 x64.
- WhatsApp Desktop instalado pela Microsoft Store (validado com 2.2647.101.0).
- WebView2 Runtime (já presente no Windows 11; validado com 158.0.4370.61).
- Conta de administrador (necessária uma vez para gravar a política do WebView2; veja abaixo).

## Instalação

1. Extraia o ZIP para uma pasta permanente, por exemplo `%LOCALAPPDATA%\Programs\WhatsAppPrivacyBlur`.
2. Abra o WhatsApp Desktop.
3. Execute `WhatsAppPrivacyBlur.exe`. Um ícone aparece na bandeja do Windows.
4. Clique no ícone → **Configurar depuração do WhatsApp…**. Leia o aviso de segurança e confirme.
   - O Windows pede permissão de administrador (UAC) para gravar **um único valor**:
     `HKCU\Software\Policies\Microsoft\Edge\WebView2\AdditionalBrowserArguments` →
     `WhatsApp.Root.exe = --remote-debugging-port=9222`.
     O valor anterior, se existir, é salvo antes em `%LOCALAPPDATA%\WhatsAppPrivacyBlur\registry-backup.json`.
5. Confirme o reinício do WhatsApp (chamadas em andamento são interrompidas).
6. O ícone fica **verde** quando o desfoque está efetivamente aplicado.

Opcional: **Abrir configurações… → Iniciar com o Windows**.

## Uso

| Ícone | Estado |
|---|---|
| Verde | Protegido (CSS aplicado e verificado na página) |
| Amarelo | Conectando / aguardando WebView2 / aguardando reinício do WhatsApp |
| Cinza | Proteção desativada ou WhatsApp fechado |
| Vermelho | Depuração não configurada, porta ocupada, página incompatível ou erro |

Menu da bandeja (clique esquerdo ou direito):

- **Proteção ativada** — liga/desliga tudo.
- **Desfocar mensagens / prévias da lista / nomes / imagens / fotos de perfil** — categorias independentes.
- **Bloqueio total** — mantém o desfoque mesmo com o mouse em cima. Atalho global: **Ctrl+Alt+B**
  (pode ser desativado nas configurações se conflitar com outro programa).
- **Reconectar / reinjetar CSS**.
- **Abrir configurações…** — intensidade (px), porta, iniciar com o Windows, atalho.
- **Abrir log técnico**.
- **Desabilitar depuração e restaurar Registro…**
- **Sair** — remove o desfoque da página antes de fechar.

Comportamento do hover:

- Mensagem: revela só o balão sob o cursor.
- Lista de conversas: revela nome, prévia e foto **somente da linha** sob o cursor.
- Cabeçalho: revela nome, subtítulo e foto ao passar sobre a área de informações da conversa.
- Botões, busca, menus e campo de digitação **nunca** são desfocados.

## Remoção

1. Menu da bandeja → **Desabilitar depuração e restaurar Registro…** → confirme (UAC).
   Só as entradas criadas pelo utilitário são removidas; valores preexistentes voltam exatamente como eram.
2. Aceite reiniciar o WhatsApp: a porta de depuração só fecha quando o WhatsApp reinicia.
   O utilitário confirma quando a porta está realmente fechada.
3. Desative **Iniciar com o Windows** (se ativado), clique em **Sair** e apague a pasta do programa.
4. Opcional: apague `%LOCALAPPDATA%\WhatsAppPrivacyBlur` (configurações, backup e logs).

Se a bandeja não abrir, use `scripts\uninstall-debug-bridge.ps1` na pasta extraída (veja [docs/TROUBLESHOOTING.md](docs/TROUBLESHOOTING.md)).

## Dados armazenados

Somente em `%LOCALAPPDATA%\WhatsAppPrivacyBlur\`:

- `settings.json` — preferências (categorias, intensidade, bloqueio total, porta, iniciar com o Windows, atalho).
- `registry-backup.json` — estado anterior do(s) valor(es) de Registro alterados.
- `logs\app.log` (+ até 2 arquivos rotacionados de 512 KB) — eventos técnicos, sem conteúdo pessoal.

Nenhuma conversa, nome, número, imagem, HTML, cookie ou token é lido para armazenamento ou enviado a qualquer lugar.
Não há telemetria nem conexões externas.

## Extensão para WhatsApp Web e PWA (Chrome/Edge)

A pasta [`extension/`](extension/) é uma extensão Manifest V3 que aplica o mesmo desfoque em
`https://web.whatsapp.com` — inclusive no WhatsApp instalado como app pelo Chrome/Edge (PWA).

Instalação (modo desenvolvedor, enquanto não está na Chrome Web Store):

1. Baixe/clone o repositório (ou extraia `privacy-blur-extension-<versão>.zip` da página de Releases).
2. Abra `chrome://extensions` (ou `edge://extensions`) e ative **Modo do desenvolvedor**.
3. **Carregar sem compactação** → selecione a pasta `extension`.
4. Se usar outra extensão de blur para o WhatsApp, desative-a (as duas brigariam pelo mesmo efeito).
5. Recarregue o WhatsApp Web / abra o app.

Uso: ícone da extensão (no PWA, menu **⋮** → extensões) para ligar/desligar categorias, bloqueio total e
intensidade. O popup só mostra **Protegido** quando o estilo está aplicado e os elementos estão de fato
desfocados. Atalho do bloqueio total: **Alt+Shift+B** (altere em `chrome://extensions/shortcuts`).

Privacidade: permissão única `storage` (preferências). Roda só em `web.whatsapp.com`; não lê texto, não faz
requisições de rede, não observa o conteúdo e não captura teclas. Ao desativar a extensão, o estilo é removido.

Seletores: `extension/selectors.js` é **gerado** de `config/selectors.json`
(`scripts\sync-extension-selectors.ps1`); um teste falha se estiverem divergentes, e outro garante que a
extensão gera exatamente o mesmo CSS que o app de Desktop.

## Desenvolvimento

Estrutura:

```text
src/WhatsAppPrivacyBlur.App/          Bandeja (WinForms), configurações, operações elevadas
src/WhatsAppPrivacyBlur.Core/         Detecção, Registro+backup, CDP, injeção de CSS, conexão
src/WhatsAppPrivacyBlur.Diagnostics/  CLI de diagnóstico/validação (desenvolvimento)
src/WhatsAppPrivacyBlur.Tests/        Testes xUnit
config/selectors.json                 Mapa de seletores (fonte única: Core + extensão)
extension/                            Extensão Chrome/Edge (MV3) para WhatsApp Web/PWA
tools/dom-survey/survey.js            Levantamento estrutural do DOM (sem conteúdo)
scripts/                              Instalação/remoção do debug bridge sem a interface
docs/                                 SECURITY.md, TROUBLESHOOTING.md
```

```powershell
dotnet build WhatsAppPrivacyBlur.slnx
dotnet test WhatsAppPrivacyBlur.slnx
.\scripts\build-release.ps1          # publica single-file e gera dist\WhatsAppPrivacyBlur-<versão>-win-x64.zip
```

CLI de diagnóstico (`src/WhatsAppPrivacyBlur.Diagnostics`):

| Comando | O que faz |
|---|---|
| `report` | Relatório do ambiente, somente leitura |
| `bridge-status` | Listener da porta, dono, endpoints `/json/version` e `/json/list` (só tipo/host) |
| `bridge-enable --hive hkcu [--port N] [--yes]` | Grava a política (requer elevação) |
| `bridge-disable` | Restaura o Registro (requer elevação) |
| `cdp-probe` | Conecta e avalia só `document.readyState` |
| `css-probe` | Estilo de prova: aplica, recarrega, remove |
| `blur-test [--hold N]` | Valida contagens, toggles, hover localizado e bloqueio total |
| `page-check` / `page-reload` | Verifica se o estilo do app está na página (opcionalmente recarrega) |
| `dom-survey --script tools\dom-survey\survey.js --phase …` | Levantamento estrutural (desenvolvimento) |

### Quando o WhatsApp mudar a interface

1. Rode `blur-test --hold 0`. Categorias com `encontrados=0` com conteúdo na tela indicam seletor quebrado.
2. Use `dom-survey` (`overview`, `side-row`, `main-header`, `message`, `paths`, `test`) para achar novos
   `data-testid`/`role`. O script **nunca** retorna texto, nomes, URLs, `aria-label`, `title`, `data-id` ou `src`.
3. Atualize `config/selectors.json` (cada regra = `scope` cujo hover revela + `target` desfocado) e o
   bloco `validatedWith`. Seletores com `{ } ; < @ \` ou vírgula de topo são rejeitados.
4. `.\scripts\sync-extension-selectors.ps1` para levar os seletores à extensão.
5. `dotnet test` + `blur-test`.

Não use seletores genéricos (`#main`, `body`, contêiner da conversa): o projeto nunca aplica blur amplo.

## Licença e aviso

[MIT](LICENSE). Projeto independente, sem afiliação, patrocínio ou endosso do WhatsApp ou da Meta.
"WhatsApp" é marca registrada de seus respectivos titulares e é usada aqui apenas para indicar compatibilidade.
