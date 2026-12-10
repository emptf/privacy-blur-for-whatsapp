using System.Text.Json;
using System.Text.Json.Nodes;

namespace WhatsAppPrivacyBlur.Core;

/// <summary>
/// Instala/atualiza/remove uma única folha de estilo identificada por <see cref="StyleId"/>.
/// Aplica imediatamente (Runtime.evaluate) e registra reinstalação em novos documentos
/// (Page.addScriptToEvaluateOnNewDocument). Não lê nem retorna conteúdo da página.
/// </summary>
public sealed class PrivacyStyleInjector(CdpClient client)
{
    public const string StyleId = "wa-privacy-blur-style";

    /// <summary>Estilo de prova da Etapa 4: moldura fixa sobre a janela, sem tocar em nenhum elemento do WhatsApp.</summary>
    public const string ProbeCss =
        "html::after{content:\"\";position:fixed;inset:0;border:4px solid #e91e63;" +
        "pointer-events:none;z-index:2147483647;box-sizing:border-box}";

    private string? _newDocumentScriptId;

    public bool HasNewDocumentScript => _newDocumentScriptId is not null;

    /// <summary>Script idempotente: cria ou atualiza o &lt;style&gt; próprio. CSS embutido como literal JSON.</summary>
    public static string BuildInstallScript(string css)
    {
        var cssLiteral = JsonSerializer.Serialize(css);
        var idLiteral = JsonSerializer.Serialize(StyleId);
        return $$"""
            (() => {
              const id = {{idLiteral}}, css = {{cssLiteral}};
              const install = () => {
                const parent = document.head || document.documentElement;
                if (!parent) return false;
                let el = document.getElementById(id);
                if (!el) {
                  el = document.createElement('style');
                  el.id = id;
                  parent.appendChild(el);
                }
                if (el.textContent !== css) el.textContent = css;
                return true;
              };
              if (!install()) document.addEventListener('readystatechange', install, { once: true });
              return true;
            })()
            """;
    }

    public static string BuildRemoveScript() =>
        $"(() => {{ const el = document.getElementById({JsonSerializer.Serialize(StyleId)}); if (el) el.remove(); return true; }})()";

    public static string BuildIsAppliedScript() =>
        $"!!document.getElementById({JsonSerializer.Serialize(StyleId)})";

    /// <summary>Aplica (ou atualiza) o CSS na página atual e em recarregamentos futuros desta sessão.</summary>
    public async Task ApplyAsync(string css, CancellationToken ct = default)
    {
        var script = BuildInstallScript(css);
        await client.SendAsync("Page.enable", ct: ct);

        // Substitui o registro anterior para não acumular scripts em reinjeções.
        await RemoveNewDocumentScriptAsync(ct);
        var res = await client.SendAsync("Page.addScriptToEvaluateOnNewDocument",
            new JsonObject { ["source"] = script }, ct: ct);
        _newDocumentScriptId = res.GetProperty("identifier").GetString();

        await client.EvaluateAsync(script, ct: ct);
    }

    /// <summary>Remove o estilo da página atual e cancela a reinstalação em novos documentos.</summary>
    public async Task RemoveAsync(CancellationToken ct = default)
    {
        await RemoveNewDocumentScriptAsync(ct);
        await client.EvaluateAsync(BuildRemoveScript(), ct: ct);
    }

    public async Task<bool> IsAppliedAsync(CancellationToken ct = default) =>
        (await client.EvaluateAsync(BuildIsAppliedScript(), ct: ct)).ValueKind == JsonValueKind.True;

    private async Task RemoveNewDocumentScriptAsync(CancellationToken ct)
    {
        if (_newDocumentScriptId is null) return;
        await client.SendAsync("Page.removeScriptToEvaluateOnNewDocument",
            new JsonObject { ["identifier"] = _newDocumentScriptId }, ct: ct);
        _newDocumentScriptId = null;
    }
}
