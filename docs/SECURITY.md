# Segurança — WhatsApp Privacy Blur

## Resumo do risco

Para aplicar o desfoque, o utilitário habilita a **porta de depuração remota (Chrome DevTools Protocol)**
do WebView2 que hospeda o WhatsApp Desktop.

> **Enquanto essa porta estiver ativa, qualquer programa executado na mesma conta do Windows pode se
> conectar a ela e controlar a página do WhatsApp** (ler mensagens, enviar mensagens, executar código na
> página). A restrição a `127.0.0.1` impede o acesso **pela rede**, mas **não autentica programas locais**.

Se você roda software não confiável na sua conta, não use este utilitário, ou desabilite a depuração quando
não precisar dela (menu → *Desabilitar depuração e restaurar Registro…* + reiniciar o WhatsApp).

## O que é alterado no sistema

| Item | Onde | Quando | Como desfazer |
|---|---|---|---|
| Política do WebView2 | `HKCU\Software\Policies\Microsoft\Edge\WebView2\AdditionalBrowserArguments`, valor `WhatsApp.Root.exe` = `--remote-debugging-port=9222` | *Configurar depuração* (com UAC) | *Desabilitar depuração e restaurar Registro…* |
| Iniciar com o Windows (opcional) | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, valor `WhatsAppPrivacyBlur` | Configurações | Desmarcar a opção |
| Arquivos do utilitário | `%LOCALAPPDATA%\WhatsAppPrivacyBlur\` | Uso normal | Apagar a pasta |

Garantias de implementação (cobertas por testes automatizados):

- O argumento é gravado **somente** para os executáveis do WhatsApp efetivamente detectados dentro do pacote
  MSIX `5319275A.WhatsAppDesktop` (nome validado por regex, deve começar com `WhatsApp`).
- **Nunca** usa o valor curinga `*`, **nunca** define a variável `WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS`
  e nunca habilita depuração para outros aplicativos WebView2.
- O estado anterior exato (existência, tipo e dado) é salvo em `registry-backup.json` **antes** da gravação.
  Se a gravação falha, nada fica para trás.
- Valores preexistentes de terceiros são preservados (o argumento é acrescentado) e restaurados exatamente.
  Configuração de depuração criada por outro programa **não é alterada**.
- Na restauração, se outro programa mudou o valor depois de nós, o valor **não** é sobrescrito.
- Chaves só são removidas se foram criadas pelo utilitário e estiverem vazias.
- A operação é idempotente.

### Por que precisa de administrador

`HKCU\Software\Policies` só é gravável por administradores no Windows. O utilitário se relança elevado
apenas para a operação específica de gravar/restaurar esse valor; a bandeja roda sem privilégios.

> **Se nenhuma janela de UAC aparecer** ao configurar a depuração, o UAC provavelmente está como
> *"Elevar sem avisar"* (`ConsentPromptBehaviorAdmin = 0`). Nessa configuração **qualquer programa** pode
> obter privilégios de administrador silenciosamente, o que amplia o risco de programas locais.
> Recomenda-se o nível padrão: *Painel de Controle → Contas de Usuário → Alterar configurações de Controle
> de Conta de Usuário → "Notificar-me somente quando aplicativos tentarem fazer alterações"*.

## Superfície de rede

- O endpoint de depuração escuta em `127.0.0.1:<porta>` (padrão 9222). O utilitário **verifica** que todos os
  listeners da porta são loopback e pertencem a um processo WebView2 filho do WhatsApp antes de conectar;
  caso contrário, recusa.
- **Não** usamos `--remote-allow-origins`: sem essa flag, o Chromium recusa conexões WebSocket vindas de
  páginas web (que sempre enviam `Origin`), o que impede que um site aberto no navegador controle o WhatsApp.
  O cliente do utilitário não envia `Origin`.
- O cliente CDP só aceita `ws://127.0.0.1` / `ws://localhost`, sem proxy.
- O utilitário **não** abre portas, **não** tem servidor HTTP/arquivos, **não** tem telemetria e **não**
  faz conexões externas.

## O que o código injetado faz na página

- Um único `<style id="wa-privacy-blur-style">` com regras `filter: blur(...)` e regras `:hover` que removem
  o filtro. Gerado a partir de `config/selectors.json`; seletores com caracteres capazes de escapar do bloco
  CSS são rejeitados. O CSS é embutido como literal JSON.
- `Page.addScriptToEvaluateOnNewDocument` reinstala o mesmo `<style>` após recarregamentos **enquanto o
  utilitário estiver conectado**.
- Diagnóstico: conta elementos por categoria e verifica o `filter` computado. **Retorna apenas números.**
- Não há `MutationObserver`, listeners de teclado, leitura de `innerText`/`innerHTML`, IndexedDB,
  LocalStorage, cookies ou interceptação de rede.
- Ao sair, o estilo é removido da página; se a conexão já tiver caído, ele some no próximo recarregamento
  do WhatsApp.

## Dados e logs

- `settings.json`: apenas preferências (testado: o arquivo contém exatamente os campos esperados).
- `logs\app.log`: eventos técnicos (estado da conexão, versão do navegador, quantidade de targets e de
  elementos por categoria, erros com tipo/mensagem/stack). **Nunca** registra conteúdo de mensagens, nomes,
  números, URLs de targets, payloads CDP ou HTML. Rotação a 512 KB, no máximo 3 arquivos.

## Fechar a porta de depuração

1. Menu → *Desabilitar depuração e restaurar Registro…* (UAC).
2. Reiniciar o WhatsApp (a porta só fecha quando o processo WebView2 reinicia).
3. O utilitário só informa "porta fechada" depois de verificar que não há mais listener na porta com o
   WhatsApp em execução.

Verificação manual:

```powershell
Get-NetTCPConnection -LocalPort 9222 -State Listen -ErrorAction SilentlyContinue
```

Sem saída = porta fechada.

## Reportar problemas

Abra uma issue descrevendo o problema **sem** anexar conteúdo de conversas. O log técnico pode ser anexado
(revise-o antes; ele não deve conter dados pessoais — se contiver, isso é um bug de segurança).
