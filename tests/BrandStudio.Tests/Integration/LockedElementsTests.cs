using System.Text;
using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.PowerBI;
using BrandStudio.Core.Processing;
using BrandStudio.Tests.Support;
using Xunit;
using S = BrandStudio.Tests.Support.SyntheticReport;

namespace BrandStudio.Tests.Integration;

/// <summary>
/// Elementos bloqueados (capa translúcida de las tablas de detalle y visuales con la anotación de bloqueo), series
/// identificadas por campo y medida, y colores de serie como tonos del tema.
/// </summary>
public sealed class LockedElementsTests : IDisposable
{
    private readonly TempDir _dir = new("locked");
    public void Dispose() => _dir.Dispose();

    private const string Overlay = "#8A5A44", Brand = "#FE5B00", Pale = "#FFBD99", Other = "#3E8A8A";

    private static string Fill(string hex, string? selector) =>
        "{\"properties\":{\"fill\":{\"solid\":{\"color\":{\"expr\":{\"Literal\":{\"Value\":\"'" + hex + "'\"}}}}}}"
        + (selector is null ? "" : ",\"selector\":" + selector) + "}";

    private static string DataSel(string entity, string property, string value) =>
        "{\"data\":[{\"scopeId\":{\"Comparison\":{\"ComparisonKind\":0,\"Left\":{\"Column\":{\"Expression\":{\"SourceRef\":{\"Entity\":\"" + entity + "\"}},\"Property\":\"" + property
        + "\"}},\"Right\":{\"Literal\":{\"Value\":\"'" + value + "'\"}}}}}]}";

    private static string Measure(string entity, string prop, string role) =>
        "\"" + role + "\":{\"projections\":[{\"field\":{\"Measure\":{\"Expression\":{\"SourceRef\":{\"Entity\":\"" + entity + "\"}},\"Property\":\"" + prop + "\"}},\"queryRef\":\"" + entity + "." + prop + "\"}]}";

    private string Build()
    {
        return S.WritePbix(_dir.File("locked.pbix"), files =>
        {
            // Capa translúcida: botón sin datos que cubre la página, con relleno al 58 % de transparencia
            files["definition/pages/p2/visuals/ov1/visual.json"] = Encoding.UTF8.GetBytes(
                "{\"name\":\"ov1\",\"position\":{\"x\":0,\"y\":0,\"z\":0,\"width\":1280,\"height\":720},\"visual\":{\"visualType\":\"actionButton\",\"objects\":{\"fill\":[{\"properties\":{\"show\":{\"expr\":{\"Literal\":{\"Value\":\"true\"}}}}},"
                + "{\"properties\":{\"transparency\":{\"expr\":{\"Literal\":{\"Value\":\"58D\"}}},\"fillColor\":{\"solid\":{\"color\":{\"expr\":{\"Literal\":{\"Value\":\"'" + Overlay + "'\"}}}}}},\"selector\":{\"id\":\"default\"}}]}}}");
            // Botón pequeño del mismo color: no es una capa
            files["definition/pages/p2/visuals/bt1/visual.json"] = Encoding.UTF8.GetBytes(
                "{\"name\":\"bt1\",\"position\":{\"x\":10,\"y\":10,\"z\":0,\"width\":120,\"height\":40},\"visual\":{\"visualType\":\"actionButton\",\"objects\":{\"fill\":[{\"properties\":{\"fillColor\":{\"solid\":{\"color\":{\"expr\":{\"Literal\":{\"Value\":\"'" + Overlay + "'\"}}}}}},\"selector\":{\"id\":\"default\"}}]}}}");
            // Dos medidas: «Contestada» primero en el visual
            var query = "{\"queryState\":{\"Y\":{\"projections\":[{\"field\":{\"Measure\":{\"Expression\":{\"SourceRef\":{\"Entity\":\"I\"}},\"Property\":\"CONTESTADA\"}},\"queryRef\":\"I.CONTESTADA\"},"
                + "{\"field\":{\"Measure\":{\"Expression\":{\"SourceRef\":{\"Entity\":\"I\"}},\"Property\":\"NO_CONTESTADA\"}},\"queryRef\":\"I.NO_CONTESTADA\"}]}}}";
            files["definition/pages/p2/visuals/ms1/visual.json"] = Encoding.UTF8.GetBytes(
                "{\"name\":\"ms1\",\"position\":{\"x\":0,\"y\":0,\"z\":0,\"width\":300,\"height\":200},\"visual\":{\"visualType\":\"barChart\",\"query\":" + query + ",\"objects\":{\"dataPoint\":["
                + Fill(Brand, "{\"metadata\":\"I.NO_CONTESTADA\"}") + "," + Fill(Brand, "{\"metadata\":\"I.CONTESTADA\"}") + "]}}}");
            // Visual con los colores bloqueados (anotación) y serie de otra tabla con el mismo nombre de columna
            var q2 = "{\"queryState\":{\"Series\":{\"projections\":[{\"field\":{\"Column\":{\"Expression\":{\"SourceRef\":{\"Entity\":\"T\"}},\"Property\":\"Estado\"}},\"queryRef\":\"T.Estado\"}]}," + Measure("I", "N", "Y") + "}}";
            files["definition/pages/p2/visuals/lk1/visual.json"] = Encoding.UTF8.GetBytes(
                "{\"name\":\"lk1\",\"position\":{\"x\":0,\"y\":300,\"z\":0,\"width\":300,\"height\":200},\"annotations\":[{\"name\":\"" + VisualInfo.ColorLockAnnotation + "\",\"value\":\"true\"}],"
                + "\"visual\":{\"visualType\":\"clusteredColumnChart\",\"query\":" + q2 + ",\"objects\":{\"dataPoint\":["
                + Fill(Other, DataSel("T", "Estado", "Abierta")) + "," + Fill(Pale, DataSel("JIRA", "Estado", "Abierta")) + "]}}}");
            // Mismo visual sin bloqueo, para el tono del tema
            files["definition/pages/p2/visuals/sh1/visual.json"] = Encoding.UTF8.GetBytes(
                "{\"name\":\"sh1\",\"position\":{\"x\":400,\"y\":300,\"z\":0,\"width\":300,\"height\":200},"
                + "\"visual\":{\"visualType\":\"clusteredColumnChart\",\"query\":" + q2 + ",\"objects\":{\"dataPoint\":["
                + Fill(Other, DataSel("T", "Estado", "Cerrada")) + "]}}}");
        });
    }

    [Fact]
    public async Task BorderColor_IsSetOnShownBordersWithoutColor_AndHasItsRole()
    {
        var path = S.WritePbix(_dir.File("borders.pbix"), files =>
        {
            for (var i = 0; i < 3; i++)
                files[$"definition/pages/p2/visuals/kp{i}/visual.json"] = Encoding.UTF8.GetBytes(
                    "{\"name\":\"kp" + i + "\",\"position\":{\"x\":0,\"y\":0,\"z\":0,\"width\":200,\"height\":100},\"visual\":{\"visualType\":\"card\",\"visualContainerObjects\":{\"border\":[{\"properties\":{\"show\":{\"expr\":{\"Literal\":{\"Value\":\"true\"}}}}}]}}}");
            // Borde oculto: no se toca
            files["definition/pages/p2/visuals/kpx/visual.json"] = Encoding.UTF8.GetBytes(
                "{\"name\":\"kpx\",\"position\":{\"x\":0,\"y\":0,\"z\":0,\"width\":200,\"height\":100},\"visual\":{\"visualType\":\"card\",\"visualContainerObjects\":{\"border\":[{\"properties\":{\"show\":{\"expr\":{\"Literal\":{\"Value\":\"false\"}}}}}]}}}");
        });
        var a = Fakes.Analyze(path);
        var cfg = new BrandingConfiguration { BorderColor = "#141414" };
        var plan = PlanBuilder.Build(a, cfg);
        Assert.Equal(3, plan.Operations.Count(o => o.Property.EndsWith("border.color") && o.Status == OperationStatus.Apply));
        var r = await new BrandingPipeline(_dir.Sub("bw"), null).RunAsync(new BrandingJob
        {
            SourcePath = path, OutputPath = _dir.File("bout.pbix"), ClientName = "X", Configuration = cfg, ValidationLevel = ValidationLevel.Structural,
        }, null, TestContext.Current.CancellationToken);
        Assert.True(r.Status == JobStatus.PendingManualValidation, string.Join(" | ", r.Errors));
        var b = Fakes.Analyze(r.OutputPath!);
        var entry = b.Inventory.Single(e => e.Hex == "#141414");
        Assert.Equal(3, entry.BorderVisualCount);
        Assert.Equal(ColorRole.Border, entry.Role);
        Assert.DoesNotContain(b.Colors, o => o.Location.VisualId == "kpx");
    }

    [Fact]
    public async Task SlicerTextColor_IsSetOnlyOnSlicersWithoutTheirOwnColor()
    {
        var path = S.WritePbix(_dir.File("slicers.pbix"), files =>
        {
            files["definition/pages/p2/visuals/sl1/visual.json"] = Encoding.UTF8.GetBytes(
                "{\"name\":\"sl1\",\"position\":{\"x\":0,\"y\":0,\"z\":0,\"width\":200,\"height\":40},\"visual\":{\"visualType\":\"slicer\",\"objects\":{\"data\":[{\"properties\":{\"mode\":{\"expr\":{\"Literal\":{\"Value\":\"'Dropdown'\"}}}}}]}}}");
            files["definition/pages/p2/visuals/sl2/visual.json"] = Encoding.UTF8.GetBytes(
                "{\"name\":\"sl2\",\"position\":{\"x\":0,\"y\":50,\"z\":0,\"width\":200,\"height\":40},\"visual\":{\"visualType\":\"slicer\",\"objects\":{\"items\":[{\"properties\":{\"fontColor\":{\"solid\":{\"color\":{\"expr\":{\"Literal\":{\"Value\":\"'#FFFFFF'\"}}}}}}}]}}}");
        });
        var cfg = new BrandingConfiguration { SlicerTextColor = "#0A0A0A" };
        var r = await new BrandingPipeline(_dir.Sub("sw"), null).RunAsync(new BrandingJob
        {
            SourcePath = path, OutputPath = _dir.File("sout.pbix"), ClientName = "X", Configuration = cfg, ValidationLevel = ValidationLevel.Structural,
        }, null, TestContext.Current.CancellationToken);
        Assert.True(r.Status == JobStatus.PendingManualValidation, string.Join(" | ", r.Errors));
        var b = Fakes.Analyze(r.OutputPath!);
        Assert.Equal("#0A0A0A", b.Colors.Single(o => o.Location.VisualId == "sl1" && o.PropertyLabel == "items.fontColor").Color?.Hex);
        // El segmentador con color propio (texto blanco sobre fondo oscuro) se conserva
        Assert.Equal("#FFFFFF", b.Colors.Single(o => o.Location.VisualId == "sl2" && o.PropertyLabel == "items.fontColor").Color?.Hex);
    }

    [Fact]
    public void FullPageButtonWithoutData_IsTheDetailOverlay_LockedByDefault()
    {
        var a = Fakes.Analyze(Build());
        var overlay = a.Colors.Where(o => o.Location.VisualId == "ov1" && o.Color?.Hex == Overlay).ToList();
        Assert.Single(overlay);
        Assert.True(overlay[0].IsOverlayBackground);
        Assert.False(a.Colors.Single(o => o.Location.VisualId == "bt1").IsOverlayBackground);

        var plan = PlanBuilder.Build(a, Fakes.Map((Overlay, "#123456")));
        Assert.Equal(OperationStatus.Protected, plan.Operations.Single(o => o.Location.VisualId == "ov1").Status);
        Assert.Equal(OperationStatus.Apply, plan.Operations.Single(o => o.Location.VisualId == "bt1").Status);

        var unlocked = Fakes.Map((Overlay, "#123456"));
        unlocked.UnlockedColors.Add(Overlay);
        Assert.Equal(OperationStatus.Apply, PlanBuilder.Build(a, unlocked).Operations.Single(o => o.Location.VisualId == "ov1").Status);
    }

    [Fact]
    public void OverlayColor_HasItsOwnRoleAndIsLocked()
    {
        var a = Fakes.Analyze(Build());
        var entry = ColorInventory.Build(a.Colors.Where(o => o.Location.VisualId == "ov1")).Single();
        ColorInventory.AssignRoles([entry], 10);
        Assert.Equal(ColorRole.Overlay, entry.Role);
        Assert.True(entry.IsLocked);
        Assert.Contains("tabla de detalle", entry.LockReason);
        Assert.Equal("Fondo translúcido de detalle", ColorInventoryEntry.RoleLabel(entry.Role));
    }

    [Fact]
    public void AnnotatedVisual_KeepsItsColors()
    {
        var a = Fakes.Analyze(Build());
        var v = a.Document.AllVisuals.Single(x => x.Id == "lk1");
        Assert.True(v.IsColorLocked);
        Assert.All(a.Colors.Where(o => o.Location.VisualId == "lk1"), o => Assert.True(o.IsInLockedVisual));
        var plan = PlanBuilder.Build(a, Fakes.Map((Other, "#123456")));
        Assert.Equal(OperationStatus.Protected, plan.Operations.Single(o => o.Location.VisualId == "lk1").Status);
        Assert.Equal(OperationStatus.Apply, plan.Operations.Single(o => o.Location.VisualId == "sh1").Status);
    }

    [Fact]
    public void SeriesAreIdentifiedByTableAndField_AndMeasuresByTheirPosition()
    {
        var a = Fakes.Analyze(Build());
        var lk = a.Colors.Where(o => o.Location.VisualId == "lk1").ToList();
        // «Estado» de otra tabla no es el campo del visual: no se ve
        Assert.True(lk.Single(o => o.Color?.Hex == Other).IsLiveSeries);
        Assert.False(lk.Single(o => o.Color?.Hex == Pale).IsLiveSeries);
        Assert.Equal("T.Estado", lk.Single(o => o.Color?.Hex == Other).SeriesField);
        Assert.Equal("Abierta", lk.Single(o => o.Color?.Hex == Other).SeriesValue);

        var ms = a.Colors.Where(o => o.Location.VisualId == "ms1").ToList();
        Assert.All(ms, o => Assert.Equal(ColorOccurrence.MeasureSeriesField, o.SeriesField));
        Assert.Equal(0, ms.Single(o => o.SeriesValue == "I.CONTESTADA").SeriesOrder);
        Assert.Equal(1, ms.Single(o => o.SeriesValue == "I.NO_CONTESTADA").SeriesOrder);
    }

    [Fact]
    public async Task ThemeTarget_TurnsTheSeriesIntoAShadeOfTheThemeColor()
    {
        var path = Build();
        var a = Fakes.Analyze(path);
        var occ = a.Colors.Single(o => o.Location.VisualId == "sh1" && o.Color?.Hex == Other);
        Assert.True(occ.CanUseThemeColor);
        var cfg = new BrandingConfiguration();
        cfg.OccurrenceThemeTargets[occ.StableKey] = new ThemeColorTarget(2, -0.25);
        cfg.LockVisualColors.Add("p2/sh1");
        var plan = PlanBuilder.Build(a, cfg);
        Assert.Contains(plan.Operations, o => o.Kind == OperationKind.Color && o.After == "Tema[2] -25 %" && o.Status == OperationStatus.Apply);
        Assert.Contains(plan.Operations, o => o.Kind == OperationKind.VisualLock && o.Status == OperationStatus.Apply);

        var r = await new BrandingPipeline(_dir.Sub("work"), null).RunAsync(new BrandingJob
        {
            SourcePath = path, OutputPath = _dir.File("out.pbix"), ClientName = "X", Configuration = cfg, ValidationLevel = ValidationLevel.Structural,
        }, null, TestContext.Current.CancellationToken);
        Assert.True(r.Status == JobStatus.PendingManualValidation, string.Join(" | ", r.Errors));
        var b = Fakes.Analyze(r.OutputPath!);
        var shade = b.Colors.Single(o => o.Location.VisualId == "sh1" && o.SeriesValue == "Cerrada");
        Assert.Equal(ColorOccurrenceKind.ThemeReference, shade.Kind);
        Assert.Equal(2, shade.ThemeColorId);
        Assert.Equal(-0.25, shade.ThemePercent);
        Assert.True(b.Document.AllVisuals.Single(v => v.Id == "sh1").IsColorLocked);
    }
}
