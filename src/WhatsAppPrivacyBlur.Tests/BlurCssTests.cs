using System.Text.Json;
using WhatsAppPrivacyBlur.Core;

namespace WhatsAppPrivacyBlur.Tests;

public class BlurCssTests
{
    private static readonly SelectorMap Map = SelectorMap.LoadDefault();

    [Fact]
    public void DefaultMap_HasRulesForEveryCategory()
    {
        foreach (var c in Enum.GetValues<BlurCategory>())
            Assert.NotEmpty(Map.For(c));
    }

    [Fact]
    public void AllEnabled_ContainsBlurAndRevealRules()
    {
        var css = BlurCssBuilder.Build(Map, new BlurOptions());
        Assert.Contains("filter:blur(5px) !important", css);
        Assert.Contains("filter:none !important", css);
        Assert.Contains("#main [data-testid=\"msg-container\"]:hover", css);
        Assert.Contains(":is([data-testid=\"cell-frame-container\"],[data-testid=\"message-yourself-row\"]):hover [data-testid=\"last-msg-status\"]", css);
        Assert.Contains(":is([data-testid=\"cell-frame-container\"],[data-testid=\"message-yourself-row\"]):hover > div:first-child", css);
        Assert.Contains("prefers-reduced-motion", css);
    }

    [Fact]
    public void LockAll_HasNoRevealRules()
    {
        var css = BlurCssBuilder.Build(Map, new BlurOptions { LockAll = true });
        Assert.Contains("blur(", css);
        Assert.DoesNotContain(":hover", css);
        Assert.DoesNotContain("filter:none", css);
    }

    [Fact]
    public void DisabledCategory_IsAbsent()
    {
        var css = BlurCssBuilder.Build(Map, new BlurOptions { ChatPreviews = false });
        Assert.DoesNotContain("last-msg-status", css);
        Assert.Contains("msg-container", css);
    }

    [Fact]
    public void NothingEnabled_ProducesEmptyCss_NeverGenericBlur()
    {
        var css = BlurCssBuilder.Build(Map, new BlurOptions { Messages = false, ChatPreviews = false, ContactNames = false, Images = false, Avatars = false });
        Assert.Equal("", css);
    }

    [Theory]
    [InlineData(0, "blur(1px)")]
    [InlineData(100, "blur(30px)")]
    [InlineData(8, "blur(8px)")]
    public void BlurPx_IsClamped(int px, string expected) =>
        Assert.Contains(expected, BlurCssBuilder.Build(Map, new BlurOptions { BlurPx = px }));

    [Fact]
    public void BlurRules_NeverTargetWholePageOrControls()
    {
        foreach (var c in Enum.GetValues<BlurCategory>())
            foreach (var r in Map.For(c))
            {
                Assert.NotEqual("#main", r.BlurSelector.Trim());
                Assert.NotEqual("#pane-side", r.BlurSelector.Trim());
                Assert.DoesNotContain("body", r.BlurSelector);
                Assert.DoesNotContain("footer", r.BlurSelector);
                Assert.DoesNotContain("compose", r.BlurSelector);
                Assert.DoesNotContain("button", r.BlurSelector);
            }
    }

    [Theory]
    [InlineData("a } body { filter: blur(9px)")]
    [InlineData("a, body")]
    [InlineData("a; b")]
    [InlineData("@import x")]
    [InlineData("a[x")]
    [InlineData("</style>")]
    public void Parse_RejectsDangerousSelectors(string bad)
    {
        var json = JsonSerializer.Serialize(new { schemaVersion = 1, categories = new { messages = new[] { new { scope = bad, target = "" } } } });
        Assert.Throws<InvalidDataException>(() => SelectorMap.Parse(json));
    }

    [Fact]
    public void Parse_RejectsUnknownCategoryAndSchema()
    {
        Assert.Throws<InvalidDataException>(() => SelectorMap.Parse("""{"schemaVersion":1,"categories":{"everything":[]}}"""));
        Assert.Throws<InvalidDataException>(() => SelectorMap.Parse("""{"schemaVersion":2,"categories":{}}"""));
    }

    [Fact]
    public void Parse_AllowsCommasInsideParentheses()
    {
        var map = SelectorMap.Parse("""{"schemaVersion":1,"categories":{"images":[{"scope":"#main","target":"img:not(.a, .b)"}]}}""");
        Assert.Single(map.For(BlurCategory.Images));
    }

    [Fact]
    public void DiagnosticsScript_ReturnsOnlyCounts()
    {
        var js = SelectorDiagnostics.BuildScript(Map);
        Assert.DoesNotContain("innerText", js);
        Assert.DoesNotContain("textContent", js);
        Assert.DoesNotContain("outerHTML", js);
        Assert.DoesNotContain("innerHTML", js);

        using var doc = JsonDocument.Parse("""{"Messages":[3,3,0],"Avatars":[2,1,0]}""");
        var parsed = SelectorDiagnostics.Parse(doc.RootElement);
        Assert.Equal(2, parsed.Count);
        Assert.Equal(new CategoryCount(BlurCategory.Avatars, 2, 1, 0), parsed[1]);
    }
}
