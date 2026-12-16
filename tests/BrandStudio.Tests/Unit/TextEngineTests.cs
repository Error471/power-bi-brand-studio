using System.Text;
using BrandStudio.Core.PowerBI.Pbix;
using BrandStudio.Core.Processing;
using BrandStudio.Core.TextEngine;
using BrandStudio.Tests.Support;
using Xunit;
using S = BrandStudio.Tests.Support.SyntheticReport;

namespace BrandStudio.Tests.Unit;

public sealed class TextEngineTests : IDisposable
{
    private readonly TempDir _dir = new("text");
    private readonly string _pbix;

    public TextEngineTests() => _pbix = S.WritePbix(_dir.File("Informe.pbix"));
    public void Dispose() => _dir.Dispose();

    private List<TextOccurrence> Texts(bool pageNames = true) => Fakes.Analyze(_pbix).Texts.Where(t => pageNames || t.Kind != TextKind.PageName).ToList();

    private static TextRule Rule(string find, string replace, bool matchCase = false, bool wholeWord = false, bool exact = false) =>
        new() { Find = find, Replace = replace, MatchCase = matchCase, WholeWord = wholeWord, ExactMatch = exact };

    [Fact]
    public void Scanner_FindsOnlyStaticTexts()
    {
        var t = Texts();
        Assert.Contains(t, x => x.Kind == TextKind.VisualTitle && x.Text == "Ventas " + S.ClientText);
        Assert.Contains(t, x => x.Kind == TextKind.TextBox && x.Text == "Informe para " + S.ClientText && x.FontSizePt == 14);
        Assert.Contains(t, x => x.Kind == TextKind.PageName && x.Text == "Resumen " + S.ClientText);
        Assert.Contains(t, x => x.Kind == TextKind.VisualTitle && x.Text == "Tarjeta");
        // Nunca nombres de entidades, medidas ni expresiones de consultas
        Assert.DoesNotContain(t, x => x.Text == S.ClientText || x.Text.Contains(S.MeasureName) || x.Text.Contains("SUM("));
        Assert.Equal(5, t.Count);
    }

    [Fact]
    public void PartialMatch_IsCaseInsensitiveByDefault()
    {
        var m = TextReplacer.FindMatches(Texts(false), [Rule("empresa abc", "Empresa XYZ")]);
        Assert.Equal(2, m.Count);
        Assert.Contains(m, x => x.NewText == "Ventas Empresa XYZ");
        Assert.Contains(m, x => x.NewText == "Informe para Empresa XYZ");
    }

    [Fact]
    public void MatchCase_RespectsCase()
    {
        Assert.Empty(TextReplacer.FindMatches(Texts(false), [Rule("empresa abc", "X", matchCase: true)]));
        Assert.Equal(2, TextReplacer.FindMatches(Texts(false), [Rule("Empresa ABC", "X", matchCase: true)]).Count);
    }

    [Fact]
    public void WholeWord_DoesNotMatchInsideWords()
    {
        Assert.Empty(TextReplacer.FindMatches(Texts(false), [Rule("Empresa AB", "X", wholeWord: true)]));
        Assert.Empty(TextReplacer.FindMatches(Texts(false), [Rule("Tarj", "X", wholeWord: true)]));
        var m = Assert.Single(TextReplacer.FindMatches(Texts(false), [Rule("Tarjeta", "Indicador", wholeWord: true)]));
        Assert.Equal("Indicador", m.NewText);
        // Sin palabra completa, sí coincide dentro de la palabra
        Assert.Equal(2, TextReplacer.FindMatches(Texts(false), [Rule("Empresa AB", "Cliente X")]).Count);
    }

    [Fact]
    public void ExactMatch_OnlyReplacesWholeText()
    {
        Assert.Empty(TextReplacer.FindMatches(Texts(false), [Rule("Ventas", "Facturación", exact: true)]));
        var m = Assert.Single(TextReplacer.FindMatches(Texts(false), [Rule("  ventas empresa abc ", "Ventas totales", exact: true)]));
        Assert.Equal("Ventas totales", m.NewText);
    }

    [Fact]
    public void MultipleRules_AreAppliedOnceOverOriginal_WithoutChaining_LongestFirst()
    {
        var m = TextReplacer.FindMatches(Texts(false), [Rule("Empresa", "Ventas"), Rule("Ventas", "Compras"), Rule("Empresa ABC", "Grupo Z")]);
        // «Ventas Empresa ABC»: «Ventas» → «Compras» y «Empresa ABC» (más largo) → «Grupo Z»; el «Ventas» resultante no se vuelve a sustituir
        Assert.Contains(m, x => x.OriginalText == "Ventas Empresa ABC" && x.NewText == "Compras Grupo Z");
        Assert.Contains(m, x => x.OriginalText == "Informe para Empresa ABC" && x.NewText == "Informe para Grupo Z");
    }

    [Fact]
    public void DisabledOrEmptyRules_AreIgnored()
    {
        var r = Rule("Empresa", "X");
        r.Enabled = false;
        Assert.Empty(TextReplacer.FindMatches(Texts(false), [r, Rule("", "Y")]));
    }

    [Fact]
    public void RegexMetacharacters_AreLiteral()
    {
        var m = TextReplacer.FindMatches(Texts(false), [Rule("A.C", "X"), Rule("(Tarjeta)", "Y")]);
        Assert.Empty(m);
    }

    [Fact]
    public void StableKey_IsStableAcrossAnalyses_AndUnique()
    {
        var k1 = Texts().Select(t => t.StableKey).ToList();
        var k2 = Texts().Select(t => t.StableKey).ToList();
        Assert.Equal(k1, k2);
        Assert.Equal(k1.Count, k1.Distinct().Count());
    }

    [Fact]
    public void OverflowRisk_IsDetectedForLongTitles()
    {
        var m = Assert.Single(TextReplacer.FindMatches(Texts(false), [Rule("Tarjeta", new string('W', 120), exact: true)]));
        Assert.True(m.OverflowRisk);
        Assert.False(TextReplacer.FindMatches(Texts(false), [Rule("Tarjeta", "Ok", exact: true)]).Single().OverflowRisk);
    }

    [Fact]
    public void Apply_ChangesOnlyStaticTexts_AndNeverQueriesMeasuresOrModel()
    {
        var cfg = new BrandingConfiguration { IncludePageNamesInText = true };
        cfg.TextRules.Add(Rule(S.ClientText, "Empresa XYZ"));
        var o = Apply.Run(_pbix, cfg, _dir.File("out.pbix"));
        Assert.Equal(3, o.Plan.ApplyCount); // título, cuadro de texto, nombre de página
        Assert.Contains(o.After.Texts, t => t.Text == "Ventas Empresa XYZ");
        Assert.Contains(o.After.Texts, t => t.Text == "Resumen Empresa XYZ");
        Assert.Contains(o.After.Texts, t => t.Text == "Informe para Empresa XYZ");
        // Identificadores de página conservados
        Assert.Equal(o.Before.Document.Pages.Select(p => p.Id), o.After.Document.Pages.Select(p => p.Id));
        // La consulta (entidad y medida) sigue intacta en el visual
        var pkg = ZipPackage.Open(o.Output);
        var v1 = Encoding.UTF8.GetString(pkg.ReadAllBytes("Report/definition/pages/p1/visuals/v1/visual.json"));
        Assert.Matches("\"Entity\"\\s*:\\s*\"" + S.ClientText + "\"", v1);
        Assert.Contains(S.MeasureName, v1);
        Assert.Contains("SUM(Ventas[Importe])", v1);
        Assert.Equal(S.MashupMarker, Encoding.UTF8.GetString(pkg.ReadAllBytes("DataMashup")));
    }

    [Fact]
    public void PageNames_AreOnlyChangedWhenRequested_AndDeselectedMatchesAreExcluded()
    {
        var cfg = new BrandingConfiguration();
        cfg.TextRules.Add(Rule(S.ClientText, "Empresa XYZ"));
        var o = Apply.Run(_pbix, cfg, _dir.File("out1.pbix"));
        Assert.Contains(o.After.Document.Pages, p => p.DisplayName == "Resumen " + S.ClientText);

        var title = Texts().Single(t => t.Kind == TextKind.VisualTitle && t.Text.Contains(S.ClientText));
        cfg.DeselectedTextMatches.Add(title.StableKey);
        var o2 = Apply.Run(_pbix, cfg, _dir.File("out2.pbix"));
        Assert.Contains(o2.After.Texts, t => t.Text == "Ventas " + S.ClientText);
        Assert.Contains(o2.After.Texts, t => t.Text == "Informe para Empresa XYZ");
        Assert.Contains(o2.Plan.Operations, op => op.Status == OperationStatus.Excluded && op.Reason.Contains("deseleccionada"));
    }

    [Fact]
    public void QuotesInReplacement_AreEncodedAsValidLiteral()
    {
        var cfg = new BrandingConfiguration();
        cfg.TextRules.Add(Rule("Tarjeta", "L'Oréal \"Q1\"", exact: true));
        var o = Apply.Run(_pbix, cfg, _dir.File("out.pbix"));
        Assert.Contains(o.After.Texts, t => t.Text == "L'Oréal \"Q1\"");
    }
}
