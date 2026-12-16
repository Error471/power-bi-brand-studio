using System.Text.Json.Nodes;
using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.Common;
using BrandStudio.Core.Processing;
using BrandStudio.Core.Themes;
using BrandStudio.Tests.Support;
using Xunit;
using S = BrandStudio.Tests.Support.SyntheticReport;

namespace BrandStudio.Tests.Unit;

public class ThemeDocumentTests
{
    private const string Theme = """
        {
          "name": "Corporativo",
          "dataColors": ["#005A9C", "#003366", "#E6F2FA80"],
          "background": "#FFFFFF",
          "foreground": "#252423",
          "good": "#1AAB40",
          "textClasses": {"title": {"color": "#003366", "fontSize": 14}},
          "visualStyles": {"*": {"*": {"background": [{"show": true}]}}},
          "vendorExtension": {"keep": [1, 2, 3], "nested": {"deep": "value"}}
        }
        """;

    [Fact]
    public void Parse_ReadsNameColorsAndResolvesThemeDataColor()
    {
        var t = ThemeDocument.Parse(Theme);
        Assert.Equal("Corporativo", t.Name);
        Assert.Equal(["#005A9C", "#003366", "#E6F2FA80"], t.DataColors.Select(c => c.HexWithAlpha).ToArray());
        Assert.Equal("#FFFFFF", t.ResolveThemeDataColor(0)!.Value.Hex);
        Assert.Equal("#252423", t.ResolveThemeDataColor(1)!.Value.Hex);
        Assert.Equal("#005A9C", t.ResolveThemeDataColor(2)!.Value.Hex);
        Assert.Equal("#003366", t.ResolveThemeDataColor(3)!.Value.Hex);
        Assert.Null(t.ResolveThemeDataColor(99));
        Assert.Equal("#1AAB40", t.GetColor("good")!.Value.Hex);
        Assert.Null(t.GetColor("bad"));
    }

    [Fact]
    public void ResolveThemeDataColor_DefaultsWhenBackgroundOrForegroundMissing()
    {
        var t = ThemeDocument.CreateEmpty("x");
        Assert.Equal("#FFFFFF", t.ResolveThemeDataColor(0)!.Value.Hex);
        Assert.Equal("#252423", t.ResolveThemeDataColor(1)!.Value.Hex);
    }

    [Theory]
    [InlineData("[1,2,3]", ErrorCode.InvalidTheme)]
    [InlineData("\"texto\"", ErrorCode.InvalidTheme)]
    [InlineData("{\"name\": ", ErrorCode.CorruptFile)]
    [InlineData("{name: 'x'}", ErrorCode.CorruptFile)]
    [InlineData("", ErrorCode.CorruptFile)]
    public void Parse_RejectsMalformedJson(string json, ErrorCode code)
    {
        var ex = Assert.Throws<BrandStudioException>(() => ThemeDocument.Parse(json));
        Assert.Equal(code, ex.Code);
    }

    [Fact]
    public void Parse_RejectsExcessiveNesting()
    {
        var deep = new string('[', 1000) + new string(']', 1000);
        Assert.Throws<BrandStudioException>(() => ThemeDocument.Parse("{\"name\":\"x\",\"a\":" + deep + "}"));
    }

    [Fact]
    public void Validate_ValidTheme_HasNoErrors_AndReportsUnknownPropertiesAsInfo()
    {
        var issues = ThemeValidator.Validate(ThemeDocument.Parse(Theme));
        Assert.DoesNotContain(issues, i => i.IsError);
        Assert.Contains(issues, i => i.Path == "vendorExtension" && i.Severity == "Información");
    }

    [Fact]
    public void Validate_DetectsStructuralErrors()
    {
        var t = ThemeDocument.Parse("""
            {"dataColors": ["#zzz", 5], "background": "blanco", "textClasses": {"title": {"color": "rojo", "fontSize": "grande"}}, "visualStyles": {"*": 3}}
            """);
        var errors = ThemeValidator.Validate(t).Where(i => i.IsError).Select(i => i.Path).ToList();
        Assert.Contains("name", errors);
        Assert.Contains("dataColors[0]", errors);
        Assert.Contains("dataColors[1]", errors);
        Assert.Contains("background", errors);
        Assert.Contains("textClasses.title.color", errors);
        Assert.Contains("textClasses.title.fontSize", errors);
        Assert.Contains("visualStyles.*", errors);
        Assert.Contains(ThemeValidator.Validate(ThemeDocument.Parse("""{"name":"x","dataColors":[]}""")), i => i.Severity == "Advertencia");
    }

    [Fact]
    public void Merge_OverlayWins_UnknownAndUntouchedPropertiesArePreserved()
    {
        var baseTheme = ThemeDocument.Parse(Theme);
        var overlay = ThemeDocument.Parse("""
            {"name": "Cliente", "dataColors": ["#692D35"], "textClasses": {"title": {"color": "#421C24"}}, "vendorExtension": {"nested": {"extra": true}}}
            """);
        var m = ThemeValidator.Merge(baseTheme, overlay);
        Assert.Equal("Cliente", m.Name);
        Assert.Equal(["#692D35"], m.DataColors.Select(c => c.Hex).ToArray());
        Assert.Equal("#421C24", m.Root["textClasses"]!["title"]!["color"]!.GetValue<string>());
        Assert.Equal(14, m.Root["textClasses"]!["title"]!["fontSize"]!.GetValue<int>()); // propiedad hermana conservada
        Assert.Equal("value", m.Root["vendorExtension"]!["nested"]!["deep"]!.GetValue<string>());
        Assert.True(m.Root["vendorExtension"]!["nested"]!["extra"]!.GetValue<bool>());
        Assert.Equal("[1,2,3]", m.Root["vendorExtension"]!["keep"]!.ToJsonString());
        Assert.Equal("#1AAB40", m.GetColor("good")!.Value.Hex);
        Assert.NotNull(m.Root["visualStyles"]);
        // Las entradas no se modifican
        Assert.Equal("Corporativo", baseTheme.Name);
        Assert.Null(overlay.Root["good"]);
    }

    [Fact]
    public void Compare_ListsDifferences()
    {
        var a = ThemeDocument.Parse(Theme);
        var b = a.Clone();
        Assert.Empty(ThemeValidator.Compare(a, b));
        b.SetColor("background", ColorValue.Parse("#F7F8FA"));
        b.SetColor("good", null);
        b.DataColors = [ColorValue.Parse("#005A9C")];
        var d = ThemeValidator.Compare(a, b).Select(x => x.Path).ToList();
        Assert.Contains("background", d);
        Assert.Contains("good", d);
        Assert.Contains("dataColors[1]", d);
        Assert.Contains("dataColors[2]", d);
        Assert.DoesNotContain("dataColors[0]", d);
    }

    [Fact]
    public void ToJson_RoundTripsAndKeepsUnknownProperties()
    {
        var t = ThemeDocument.Parse(Theme);
        var again = ThemeDocument.Parse(t.ToJson());
        Assert.Empty(ThemeValidator.Compare(t, again));
        Assert.DoesNotContain("\r\n", t.ToJson());
        Assert.Equal(JsonNode.Parse(t.ToJson(false))!.ToJsonString(), JsonNode.Parse(t.ToJson(true))!.ToJsonString());
    }

    [Fact]
    public void Load_RejectsOversizedFiles()
    {
        using var d = new TempDir("theme");
        var f = d.File("big.json");
        using (var fs = File.Create(f)) fs.SetLength(21L * 1024 * 1024);
        Assert.Equal(ErrorCode.InvalidTheme, Assert.Throws<BrandStudioException>(() => ThemeDocument.Load(f)).Code);
    }

    [Fact]
    public void ThemeOverlay_InReport_KeepsSemanticKeysAndUnknownProperties()
    {
        using var d = new TempDir("theme");
        var pbix = S.WritePbix(d.File("r.pbix"));
        var cfg = new BrandingConfiguration { ThemeOverlayJson = """{"name":"Cliente","dataColors":["#692D35","#421C24"],"bad":"#0000FF","background":"#FAFAFA"}""" };
        var o = Apply.Run(pbix, cfg, d.File("out.pbix"));
        var t = o.After.CustomTheme!;
        Assert.Equal("Cliente", t.Name);
        Assert.Equal(["#692D35", "#421C24"], t.DataColors.Select(c => c.Hex).ToArray());
        Assert.Equal("#FAFAFA", t.GetColor("background")!.Value.Hex);
        Assert.Equal(S.Red, t.GetColor("bad")!.Value.Hex); // color de estado protegido
        Assert.True(t.Root["customProp"]!["keep"]!.GetValue<bool>());
        Assert.Equal(1, t.Root["customProp"]!["nested"]!["a"]!.GetValue<int>());
    }
}
