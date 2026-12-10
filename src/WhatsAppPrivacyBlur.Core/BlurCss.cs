using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WhatsAppPrivacyBlur.Core;

public enum BlurCategory { Messages, ChatPreviews, ContactNames, Images, Avatars }

/// <summary>
/// Uma regra: <c>scope</c> é o elemento cujo hover revela; <c>target</c> (opcional) é o descendente desfocado.
/// Target vazio = o próprio scope é desfocado.
/// </summary>
public sealed record SelectorRule(
    [property: JsonPropertyName("scope")] string Scope,
    [property: JsonPropertyName("target")] string Target,
    [property: JsonPropertyName("note")] string? Note = null)
{
    public string BlurSelector => Target.Length == 0 ? Scope : $"{Scope} {Target}";
    public string RevealSelector => Target.Length == 0 ? $"{Scope}:hover" : $"{Scope}:hover {Target}";
}

public sealed class SelectorMap
{
    [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; init; }
    [JsonPropertyName("categories")] public Dictionary<string, List<SelectorRule>> Categories { get; init; } = [];

    public IReadOnlyList<SelectorRule> For(BlurCategory c) =>
        Categories.TryGetValue(JsonNamingPolicy.CamelCase.ConvertName(c.ToString()), out var rules) ? rules : [];

    public static SelectorMap Parse(string json)
    {
        var map = JsonSerializer.Deserialize<SelectorMap>(json) ?? throw new InvalidDataException("selectors.json vazio.");
        if (map.SchemaVersion != 1) throw new InvalidDataException($"schemaVersion {map.SchemaVersion} não suportado.");
        foreach (var (name, rules) in map.Categories)
        {
            if (!Enum.TryParse<BlurCategory>(name, ignoreCase: true, out _))
                throw new InvalidDataException($"Categoria desconhecida: {name}");
            foreach (var r in rules) { Validate(r.Scope, allowEmpty: false); Validate(r.Target, allowEmpty: true); }
        }
        return map;
    }

    /// <summary>Seletor não pode fechar o bloco CSS nem conter vírgula de topo (que escaparia do escopo).</summary>
    private static void Validate(string selector, bool allowEmpty)
    {
        if (selector.Length == 0 && allowEmpty) return;
        if (string.IsNullOrWhiteSpace(selector) || selector.IndexOfAny(['{', '}', ';', '<', '@', '\\', '\n', '\r']) >= 0)
            throw new InvalidDataException($"Seletor inválido: {selector}");
        int depth = 0;
        foreach (var ch in selector)
        {
            if (ch is '(' or '[') depth++;
            else if (ch is ')' or ']') depth--;
            else if (ch == ',' && depth == 0) throw new InvalidDataException($"Seletor com vírgula de topo não é permitido: {selector}");
            if (depth < 0) throw new InvalidDataException($"Seletor desbalanceado: {selector}");
        }
        if (depth != 0) throw new InvalidDataException($"Seletor desbalanceado: {selector}");
    }

    /// <summary>Mapa embutido (config/selectors.json no momento do build).</summary>
    public static SelectorMap LoadDefault()
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("WhatsAppPrivacyBlur.Core.selectors.json")
            ?? throw new InvalidOperationException("selectors.json embutido não encontrado.");
        using var r = new StreamReader(s);
        return Parse(r.ReadToEnd());
    }
}

public sealed record BlurOptions
{
    public bool Messages { get; init; } = true;
    public bool ChatPreviews { get; init; } = true;
    public bool ContactNames { get; init; } = true;
    public bool Images { get; init; } = true;
    public bool Avatars { get; init; } = true;
    public bool LockAll { get; init; }
    public int BlurPx { get; init; } = 5;

    public bool IsEnabled(BlurCategory c) => c switch
    {
        BlurCategory.Messages => Messages,
        BlurCategory.ChatPreviews => ChatPreviews,
        BlurCategory.ContactNames => ContactNames,
        BlurCategory.Images => Images,
        BlurCategory.Avatars => Avatars,
        _ => false,
    };
}

/// <summary>Gera a folha de estilo de blur somente a partir do mapa de seletores validado.</summary>
public static class BlurCssBuilder
{
    public static string Build(SelectorMap map, BlurOptions o)
    {
        var px = Math.Clamp(o.BlurPx, 1, 30);
        var blur = new List<string>();
        var reveal = new List<string>();
        foreach (var c in Enum.GetValues<BlurCategory>())
        {
            if (!o.IsEnabled(c)) continue;
            foreach (var r in map.For(c))
            {
                blur.Add(r.BlurSelector);
                reveal.Add(r.RevealSelector);
            }
        }
        if (blur.Count == 0) return "";

        var sb = new StringBuilder();
        sb.Append("/* WhatsApp Privacy Blur */\n");
        // :is() assume a maior especificidade da lista; a lista de revelação tem sempre +1 pseudo-classe
        // (:hover) em relação à de blur, então a revelação vence quando ambas casam.
        sb.Append(":is(").Append(string.Join(",\n", blur)).Append(")")
          .Append($"{{filter:blur({px}px) !important;transition:filter 120ms ease}}\n");
        if (!o.LockAll)
            sb.Append(":is(").Append(string.Join(",\n", reveal)).Append(")")
              .Append("{filter:none !important}\n");
        sb.Append("@media (prefers-reduced-motion: reduce){")
          .Append(":is(").Append(string.Join(",", blur)).Append("){transition:none !important}}\n");
        return sb.ToString();
    }
}
