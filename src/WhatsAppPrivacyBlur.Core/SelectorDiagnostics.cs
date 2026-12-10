using System.Text.Json;

namespace WhatsAppPrivacyBlur.Core;

public sealed record CategoryCount(BlurCategory Category, int Matched, int Blurred, int InvalidSelectors);

/// <summary>
/// Conta, por categoria, quantos elementos cada seletor encontra e quantos estão efetivamente desfocados
/// (filter computado contém blur). Retorna somente números.
/// </summary>
public static class SelectorDiagnostics
{
    public static string BuildScript(SelectorMap map)
    {
        var rules = Enum.GetValues<BlurCategory>().ToDictionary(c => c.ToString(), c => map.For(c).Select(r => r.BlurSelector).ToArray());
        return $$"""
            (() => {
              const rules = {{JsonSerializer.Serialize(rules)}};
              const out = {};
              for (const [cat, sels] of Object.entries(rules)) {
                const seen = new Set(); let invalid = 0;
                for (const s of sels) {
                  try { document.querySelectorAll(s).forEach(e => seen.add(e)); } catch { invalid++; }
                }
                let blurred = 0;
                seen.forEach(e => { if ((getComputedStyle(e).filter || '').includes('blur')) blurred++; });
                out[cat] = [seen.size, blurred, invalid];
              }
              return out;
            })()
            """;
    }

    public static async Task<IReadOnlyList<CategoryCount>> RunAsync(CdpClient client, SelectorMap map, CancellationToken ct = default)
    {
        var res = await client.EvaluateAsync(BuildScript(map), ct: ct);
        return Parse(res);
    }

    public static IReadOnlyList<CategoryCount> Parse(JsonElement res) =>
        Enum.GetValues<BlurCategory>()
            .Where(c => res.ValueKind == JsonValueKind.Object && res.TryGetProperty(c.ToString(), out _))
            .Select(c =>
            {
                var a = res.GetProperty(c.ToString());
                return new CategoryCount(c, a[0].GetInt32(), a[1].GetInt32(), a[2].GetInt32());
            })
            .ToList();
}
