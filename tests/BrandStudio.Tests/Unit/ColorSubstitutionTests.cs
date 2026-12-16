using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.PowerBI;
using BrandStudio.Core.Processing;
using BrandStudio.Tests.Support;
using Xunit;
using S = BrandStudio.Tests.Support.SyntheticReport;

namespace BrandStudio.Tests.Unit;

/// <summary>Sustitución de colores sobre un informe sintético: simultaneidad, protecciones y exclusiones.</summary>
public sealed class ColorSubstitutionTests : IDisposable
{
    private const string Wine = "#692D35";
    private const string NewGreen = "#00AA44";
    private readonly TempDir _dir = new("colors");
    private readonly string _pbix;

    public ColorSubstitutionTests() => _pbix = S.WritePbix(_dir.File("Informe.pbix"));
    public void Dispose() => _dir.Dispose();

    private ApplyOutcome Run(BrandingConfiguration cfg) => Apply.Run(_pbix, cfg, _dir.File($"out_{Guid.NewGuid():N}.pbix"));

    [Fact]
    public void BuildColorMap_IgnoresDisabledInvalidAndIdentityMappings_AndNormalizesHex()
    {
        var cfg = new BrandingConfiguration();
        cfg.ColorMappings.Add(new ColorMapping { Source = "#005a9c", Target = "rgb(105,45,53)" });
        cfg.ColorMappings.Add(new ColorMapping { Source = "#003366", Target = "#111111", Enabled = false });
        cfg.ColorMappings.Add(new ColorMapping { Source = "nope", Target = "#111111" });
        cfg.ColorMappings.Add(new ColorMapping { Source = "#E6F2FA", Target = "#e6f2fa" });
        var map = PlanBuilder.BuildColorMap(cfg);
        Assert.Single(map);
        Assert.Equal(Wine, map["#005A9C"].Hex);
    }

    [Fact]
    public void SimultaneousSubstitution_DoesNotChain()
    {
        // A→B y B→C: lo que era A acaba en B (no en C) y lo que era B acaba en C
        var o = Run(Fakes.Map((S.Primary, S.Dark), (S.Dark, Wine)));
        var v1 = o.After.Colors.Where(c => c.Location.VisualId == "v1").ToList();
        Assert.Equal(S.Dark, v1.Single(c => c.ObjectName == "dataPoint" && !c.HasSelector).Color!.Value.Hex);
        Assert.Equal(Wine, v1.Single(c => c.ObjectName == "dataPoint" && c.HasSelector).Color!.Value.Hex);
        Assert.Equal(Wine, v1.Single(c => c.ObjectName == "title").Color!.Value.Hex);
        Assert.Equal(S.Dark, Fakes.VisualColors(o.After, "v2").Single()); // texto del cuadro de texto (hex directo)
        Assert.Equal([S.Dark, Wine, S.Light], o.After.CustomTheme!.DataColors.Select(c => c.Hex));
        Assert.DoesNotContain(o.After.Colors, c => c.Kind != ColorOccurrenceKind.ThemeReference && c.Location.VisualId is "v1" or "v2" && c.Color!.Value.Hex == S.Primary);
    }

    [Fact]
    public void ConditionalFormatting_IsProtectedByDefault()
    {
        var o = Run(Fakes.Map((S.Primary, Wine)));
        Assert.Equal([S.Primary, S.Red], Fakes.VisualColors(o.After, "v4"));
        Assert.Contains(o.Plan.Operations, op => op.Location.VisualId == "v4" && op.Status == OperationStatus.Protected);
        Assert.All(o.After.Colors.Where(c => c.Location.VisualId == "v4"), c => Assert.Equal(SemanticClass.Conditional, c.Semantic));
    }

    [Fact]
    public void ConditionalFormatting_CanBeUnprotectedExplicitly()
    {
        var cfg = Fakes.Map((S.Primary, Wine));
        cfg.ProtectConditionalFormatting = false;
        var o = Run(cfg);
        Assert.Equal([Wine, S.Red], Fakes.VisualColors(o.After, "v4"));
    }

    [Fact]
    public void SemanticAndAmbiguousColors_AreProtectedByDefault()
    {
        var o = Run(Fakes.Map((S.Red, NewGreen)));
        Assert.Equal(0, o.Plan.ApplyCount);
        Assert.Contains(o.Plan.Operations, op => op.Kind == OperationKind.ThemeColor && op.Property == "bad" && op.Status == OperationStatus.Protected);
        Assert.Contains(o.Plan.Operations, op => op.Location.VisualId == "v5" && op.Status == OperationStatus.Protected && op.Reason.Contains("ambigua", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(S.Red, o.After.CustomTheme!.GetColor("bad")!.Value.Hex);
        Assert.Equal(S.Red, Fakes.VisualColors(o.After, "v5").Single());
    }

    [Fact]
    public void AmbiguousColor_ConfirmedAsCorporate_IsReplaced_ButThemeStatusColorStaysProtected()
    {
        var cfg = Fakes.Map((S.Red, NewGreen));
        cfg.ConfirmedCorporateColors.Add(S.Red);
        var o = Run(cfg);
        Assert.Equal(NewGreen, Fakes.VisualColors(o.After, "v5").Single());
        Assert.Equal(S.Red, o.After.CustomTheme!.GetColor("bad")!.Value.Hex);
        Assert.Equal(S.Red, Fakes.VisualColors(o.After, "v4")[1]); // formato condicional
    }

    [Fact]
    public void SemanticProtection_CanBeDisabledExplicitly()
    {
        var cfg = Fakes.Map((S.Red, NewGreen));
        cfg.ProtectSemanticColors = false;
        var o = Run(cfg);
        Assert.Equal(NewGreen, o.After.CustomTheme!.GetColor("bad")!.Value.Hex);
        Assert.Equal(NewGreen, Fakes.VisualColors(o.After, "v5").Single());
        Assert.Equal(S.Red, Fakes.VisualColors(o.After, "v4")[1]); // el condicional sigue protegido
    }

    [Fact]
    public void ExplicitlyProtectedColor_IsNeverReplaced()
    {
        var cfg = Fakes.Map((S.Primary, Wine));
        cfg.ProtectedColors.Add(S.Primary);
        var o = Run(cfg);
        Assert.Equal(0, o.Plan.ApplyCount);
        Assert.Contains(S.Primary, o.After.CustomTheme!.DataColors.Select(c => c.Hex));
    }

    [Fact]
    public void ExcludedPage_KeepsColors_AndThemeReferencesAreFrozen()
    {
        var cfg = Fakes.Map((S.Primary, Wine));
        cfg.Scope.ExcludedPages.Add("p2");
        var o = Run(cfg);
        Assert.Equal(S.Primary, Fakes.VisualColors(o.After, "w2").Single());
        // w1 heredaba dataColors[0] del tema, que cambia: se fija su color original como literal
        Assert.Contains(o.Plan.ToApply, op => op.Kind == OperationKind.ThemeFreeze && op.Location.VisualId == "w1");
        var w1 = o.After.Colors.Single(c => c.Location.VisualId == "w1");
        Assert.Equal(ColorOccurrenceKind.ExplicitLiteral, w1.Kind);
        Assert.Equal(S.Primary, w1.Color!.Value.Hex);
        // En la página incluida sí se aplica
        Assert.Equal(Wine, o.After.Colors.Single(c => c.Location.VisualId == "v1" && c.ObjectName == "dataPoint" && !c.HasSelector).Color!.Value.Hex);
    }

    [Fact]
    public void HiddenPages_CanBeExcluded()
    {
        var cfg = Fakes.Map((S.Primary, Wine));
        cfg.Scope.IncludeHiddenPages = false;
        var o = Run(cfg);
        Assert.Equal(S.Primary, Fakes.VisualColors(o.After, "w2").Single());
        Assert.Contains(o.Plan.Operations, op => op.Location.VisualId == "w2" && op.Status == OperationStatus.Excluded && op.Reason.Contains("oculta"));
    }

    [Fact]
    public void ExcludedVisual_KeepsAllItsColors()
    {
        var cfg = Fakes.Map((S.Primary, Wine), (S.Dark, "#421C24"));
        cfg.Scope.ExcludedVisuals.Add("p1/v1");
        var o = Run(cfg);
        Assert.Equal(Fakes.VisualColors(o.Before, "v1"), Fakes.VisualColors(o.After, "v1"));
        Assert.Equal(Wine, Fakes.VisualColors(o.After, "v2").Single());
    }

    [Fact]
    public void ExcludedVisualType_AndExcludedPart_AndExcludedProperty()
    {
        var cfg = Fakes.Map((S.Primary, Wine), (S.Dark, "#421C24"));
        cfg.Scope.ExcludedVisualTypes.Add("pieChart");
        cfg.Scope.ExcludedParts.Add(FormatPart.Titles);
        cfg.Scope.ExcludedProperties.Add("outspacePane.backgroundColor");
        cfg.ColorMappings.Add(new ColorMapping { Source = S.Light, Target = "#F6E8EB" });
        var o = Run(cfg);
        Assert.Equal(S.Primary, Fakes.VisualColors(o.After, "w2").Single());
        Assert.Equal(S.Dark, o.After.Colors.Single(c => c.Location.VisualId == "v1" && c.ObjectName == "title").Color!.Value.Hex);
        Assert.Equal(S.Light, o.After.Colors.Single(c => c.ObjectName == "outspacePane").Color!.Value.Hex);
        Assert.Equal("#F6E8EB", o.After.CustomTheme!.DataColors[2].Hex); // el tema sí cambia
    }

    [Fact]
    public void ApplyToThemeOrVisualsOnly()
    {
        var cfg = Fakes.Map((S.Primary, Wine));
        cfg.ApplyColorsToTheme = false;
        var o = Run(cfg);
        Assert.Equal(S.Primary, o.After.CustomTheme!.DataColors[0].Hex);
        Assert.Equal(Wine, Fakes.VisualColors(o.After, "w2").Single());

        var cfg2 = Fakes.Map((S.Primary, Wine));
        cfg2.ApplyColorsToVisuals = false;
        var o2 = Run(cfg2);
        Assert.Equal(Wine, o2.After.CustomTheme!.DataColors[0].Hex);
        Assert.Equal(S.Primary, Fakes.VisualColors(o2.After, "w2").Single());
    }

    [Fact]
    public void DisabledOperation_IsSkipped_AndOperationIdsAreStableAcrossAnalyses()
    {
        var cfg = Fakes.Map((S.Primary, Wine));
        var a1 = Fakes.Analyze(_pbix);
        var p1 = PlanBuilder.Build(a1, cfg);
        var p2 = PlanBuilder.Build(Fakes.Analyze(_pbix), cfg);
        Assert.Equal(p1.Operations.Select(o => o.Id), p2.Operations.Select(o => o.Id));
        Assert.Equal(p1.Operations.Count, p1.Operations.Select(o => o.Id).Distinct().Count());

        var w2Op = p1.ToApply.Single(o => o.Location.VisualId == "w2");
        cfg.DisabledOperations.Add(w2Op.Id);
        var o = Run(cfg);
        Assert.Equal(S.Primary, Fakes.VisualColors(o.After, "w2").Single());
        Assert.Equal(p1.ApplyCount - 1, o.Plan.ApplyCount);
    }

    [Fact]
    public void ColorDetection_FindsExplicitThemeAndInheritedColors()
    {
        var a = Fakes.Analyze(_pbix);
        Assert.Equal(S.PageCount, a.PageCount);
        Assert.Equal(S.VisualCount, a.VisualCount);
        var primary = a.Inventory.Single(e => e.Hex == S.Primary);
        Assert.True(primary.ExplicitCount >= 4);
        Assert.Equal(1, primary.ThemeCount);
        Assert.Equal(1, primary.InheritedCount); // ThemeDataColor ColorId 2 = dataColors[0]
        Assert.Contains("Detalle", primary.Pages);
        var themeRef = a.Colors.Single(c => c.Kind == ColorOccurrenceKind.ThemeReference);
        Assert.Equal(2, themeRef.ThemeColorId);
        Assert.Equal(S.Primary, themeRef.Color!.Value.Hex);
        Assert.Equal(2, a.ConditionalColorCount);
        Assert.Equal(1, a.HiddenPageCount);
    }
}
