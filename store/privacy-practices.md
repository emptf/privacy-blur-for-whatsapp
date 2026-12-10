# Aba "Práticas de privacidade" — respostas prontas

Copie os textos abaixo nos campos correspondentes do painel da Chrome Web Store (o inglês costuma ser
revisado mais rápido; use-o se a revisão pedir).

## Finalidade única (Single purpose)

**PT:** Desfocar o conteúdo do WhatsApp Web (mensagens, nomes, prévias e fotos) e revelar apenas o item sob o
cursor do mouse, para proteger a privacidade de quem está na frente da tela.

**EN:** Blur WhatsApp Web content (messages, names, previews and photos) and reveal only the item under the
mouse cursor, protecting on-screen privacy.

## Justificativa das permissões (Permission justification)

**storage**

- **PT:** Guardar localmente as preferências do usuário (categorias de desfoque ligadas, intensidade e
  bloqueio total). Nenhum dado de conversa é armazenado.
- **EN:** Store the user's preferences locally (enabled blur categories, intensity and lock mode). No chat data
  is stored.

**Permissão de host / content script em `https://web.whatsapp.com/*`** (se o formulário perguntar)

- **PT:** Necessária para inserir a folha de estilo (CSS) que desfoca os elementos do WhatsApp Web. A extensão
  não roda em nenhum outro site.
- **EN:** Required to insert the stylesheet (CSS) that blurs WhatsApp Web elements. The extension runs on no
  other site.

## Código remoto (Remote code)

**Não, não estou usando código remoto.** / **No, I am not using remote code.**

Todo o código está no pacote; não há `eval`, scripts externos ou downloads de código.

## Uso de dados (Data usage)

Marque **nenhuma** das categorias de dados coletados:

| Categoria | Coleta? |
|---|---|
| Informações de identificação pessoal | Não |
| Informações de saúde | Não |
| Informações financeiras e de pagamento | Não |
| Informações de autenticação | Não |
| Comunicações pessoais | **Não** (a extensão não lê o conteúdo; só aplica CSS) |
| Localização | Não |
| Histórico da Web | Não |
| Atividade do usuário | Não |
| Conteúdo do site | **Não** (conta elementos desfocados, só números, que não saem do navegador) |

Marque as três certificações:

- [x] Não vendo nem transfiro dados de usuários para terceiros, fora dos casos de uso aprovados.
- [x] Não uso nem transfiro dados de usuários para finalidades não relacionadas à finalidade única do item.
- [x] Não uso nem transfiro dados de usuários para determinar crédito ou para fins de empréstimo.

## URL da política de privacidade

https://github.com/emptf/privacy-blur-for-whatsapp/blob/main/PRIVACY.md
