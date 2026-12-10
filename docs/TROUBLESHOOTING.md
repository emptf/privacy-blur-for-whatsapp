# Solução de problemas

O estado atual aparece na primeira linha do menu da bandeja e no log técnico (menu → *Abrir log técnico*).

| Estado | Causa provável | O que fazer |
|---|---|---|
| WhatsApp não encontrado | WhatsApp Desktop fechado (ou não é a versão da Microsoft Store) | Abra o WhatsApp Desktop. O WhatsApp Web no navegador não é suportado (por design). |
| Depuração local não configurada | Política do WebView2 ausente | Menu → *Configurar depuração do WhatsApp…* |
| Aguardando reinicialização para habilitar a depuração | Política gravada, mas o WhatsApp foi aberto antes | Menu → *Reiniciar o WhatsApp para ativar a proteção…*, ou feche e abra o WhatsApp |
| Aguardando WebView2 | O WhatsApp acabou de abrir | Aguarde alguns segundos |
| Porta 9222 ocupada por outro programa | Outro app usa a porta (ex.: navegador com depuração, outra ferramenta de blur) | Feche o outro programa, ou mude a porta em *Configurações* e configure a depuração de novo |
| Porta exposta fora do loopback; conexão recusada | Alguém configurou a depuração escutando na rede | Remova a configuração estranha; o utilitário não conecta por segurança |
| Alvo CDP encontrado, mas página incompatível | Nenhuma (ou mais de uma) página `web.whatsapp.com` | Aguarde o WhatsApp carregar; *Reconectar*; se persistir, o WhatsApp pode ter mudado de arquitetura |
| Erro de conexão | Falha transitória | O utilitário tenta de novo sozinho a cada 3 s; veja o log |

## O desfoque não aparece em algum elemento

A interface do WhatsApp muda com frequência. Verifique com o CLI de diagnóstico, gerado ao compilar o
código-fonte (`src/WhatsAppPrivacyBlur.Diagnostics`; não vem no ZIP):

```powershell
WhatsAppPrivacyBlur.Diagnostics.exe blur-test --hold 0
```

Uma categoria com `encontrados=0` com conteúdo dessa categoria visível indica que o seletor precisa ser
atualizado em `config/selectors.json`. O utilitário **não** aplica desfoque genérico como alternativa.

Áreas ainda não mapeadas na versão 0.1.0: resultados de busca, conversas arquivadas, painel de dados do
contato/grupo, visualizador de mídia em tela cheia, status.

## Outra ferramenta de blur em execução

Duas ferramentas conectadas ao mesmo WhatsApp podem remover o estilo uma da outra ou disputar a porta.
Feche a outra (por exemplo, protótipos antigos do WhatsApp Privacy Blur).

## Atalho Ctrl+Alt+B não funciona

Outro programa já registrou o atalho (um aviso aparece ao iniciar). Desative o atalho em *Configurações* e
use o menu.

## Restaurar o Registro sem a bandeja

Se a bandeja não abre ou já foi fechada, na pasta extraída do ZIP (o script usa o `WhatsAppPrivacyBlur.exe` da pasta):

```powershell
.\scripts\uninstall-debug-bridge.ps1
```

O script executa `WhatsAppPrivacyBlur.exe --elevated-restore-bridge` elevado, que usa o backup em
`%LOCALAPPDATA%\WhatsAppPrivacyBlur\registry-backup.json`. Se o backup também tiver sido apagado e o
valor tiver sido criado pelo utilitário (não existia antes), remova-o manualmente — **apenas** o valor
`WhatsApp.Root.exe` e somente se contiver `--remote-debugging-port`:

```powershell
reg query "HKCU\Software\Policies\Microsoft\Edge\WebView2\AdditionalBrowserArguments"
reg delete "HKCU\Software\Policies\Microsoft\Edge\WebView2\AdditionalBrowserArguments" /v WhatsApp.Root.exe
```

(O segundo comando exige um terminal como administrador.) Depois reinicie o WhatsApp.

## Coletar diagnóstico para suporte

Com o CLI de diagnóstico compilado a partir do código-fonte:

```powershell
WhatsAppPrivacyBlur.Diagnostics.exe report
WhatsAppPrivacyBlur.Diagnostics.exe bridge-status
```

As saídas contêm apenas dados técnicos (processos, versões, portas, Registro). Revise antes de compartilhar.
