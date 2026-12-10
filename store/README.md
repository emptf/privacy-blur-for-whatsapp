# Publicação na Chrome Web Store (e Edge Add-ons)

Material pronto para o envio da extensão `extension/`.

| Arquivo | Uso |
|---|---|
| `listing.pt-BR.md` | Nome, resumo e descrição em português |
| `listing.en.md` | Os mesmos textos em inglês (idioma adicional) |
| `privacy-practices.md` | Respostas da aba "Práticas de privacidade" |
| `promo-small-440x280.png` | Bloco promocional pequeno (obrigatório) |
| `promo-marquee-1400x560.png` | Bloco promocional grande (opcional) |
| `screenshots/` | Capturas 1280×800 — **não versionadas** (podem conter conteúdo pessoal, ainda que desfocado) |
| `../PRIVACY.md` | Política de privacidade (URL abaixo) |

Arte promocional: `tools/store/make-promo.ps1` (regera os PNGs).
Capturas: `WhatsAppPrivacyBlur.Diagnostics.exe store-screenshot --out store\screenshots\01.png` com o WhatsApp
Desktop conectado (aplica desfoque forte + bloqueio total só durante a captura).

## Checklist — Chrome Web Store

1. **Conta**: https://chrome.google.com/webstore/devconsole → registrar (taxa única de US$ 5, exige verificação
   em duas etapas na conta Google).
2. **Pacote**: `.\scripts\build-release.ps1` → `dist\privacy-blur-extension-<versão>.zip`
   (ou baixe do Release no GitHub). Painel → **Novo item** → envie o ZIP.
3. **Ficha da loja** (aba *Store listing*):
   - Descrição: `listing.pt-BR.md` (e adicione inglês com `listing.en.md`).
   - Categoria: Produtividade › Ferramentas.
   - Ícone: já vem do pacote (`icons/128.png`).
   - Bloco promocional pequeno: `promo-small-440x280.png`. Grande (opcional): `promo-marquee-1400x560.png`.
   - Capturas: 1 a 5 imagens 1280×800 de `screenshots/`. **Confira cada uma** antes: nada legível.
   - Site oficial: https://github.com/emptf/privacy-blur-for-whatsapp
   - URL de suporte: https://github.com/emptf/privacy-blur-for-whatsapp/issues
4. **Práticas de privacidade**: copie de `privacy-practices.md`. Política:
   https://github.com/emptf/privacy-blur-for-whatsapp/blob/main/PRIVACY.md
5. **Distribuição**: Público; todas as regiões.
6. **Enviar para revisão**. Costuma levar de alguns dias a algumas semanas.

### Atualizações

Aumente `version` em `extension/manifest.json`, rode `build-release.ps1` e envie o ZIP novo no mesmo item
(*Pacote → Enviar novo pacote*). Mudanças de seletor (`config/selectors.json`) exigem rodar
`scripts\sync-extension-selectors.ps1` antes.

### Motivos comuns de reprovação (e como este pacote já evita)

- **Marca registrada / se passar pelo oficial** — nome "… for WhatsApp Web", sem logotipo do WhatsApp, aviso de
  "sem afiliação" na descrição.
- **Permissões excessivas** — apenas `storage` + content script restrito a `web.whatsapp.com`.
- **Finalidade única vaga** — texto objetivo em `privacy-practices.md`.
- **Código ofuscado/remoto** — nenhum; todo o JS é legível e está no pacote.
- **Capturas com dados pessoais** — use apenas capturas com tudo desfocado.

## Microsoft Edge Add-ons (sem taxa)

1. https://partner.microsoft.com/dashboard/microsoftedge → registrar como desenvolvedor (gratuito).
2. **Criar extensão** → envie o mesmo ZIP.
3. Reaproveite os mesmos textos, imagens e respostas de privacidade (os campos são equivalentes).
