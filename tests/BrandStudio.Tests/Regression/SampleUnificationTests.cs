using BrandStudio.Automation;
using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.Common;
using BrandStudio.Core.PowerBI;
using BrandStudio.Core.Processing;
using BrandStudio.Tests.Support;
using Xunit;

namespace BrandStudio.Tests.Regression;

/// <summary>
/// Unificación cromática del informe de ejemplo (<see cref="SampleUnification"/>), comprobada sobre copias:
/// datos solo en principal y secundario, valores y etiquetas en negro, formato condicional intacto.
/// <see cref="GenerateUnifiedSample"/> (explícita) genera samples/Informe_Ejemplo_Unificado.pbix validándolo en Power BI Desktop.
/// </summary>
public sealed class SampleUnificationTests(SampleFixture sample, ITestOutputHelper output) : IClassFixture<SampleFixture>, IDisposable
{
    private readonly TempDir _dir = new("unify");
    private static readonly ColorValue P = ColorValue.Parse(SampleUnification.Principal), S = ColorValue.Parse(SampleUnification.Secundario);

    public void Dispose()
    {
        _dir.Dispose();
        if (sample.OriginalHash != null) Assert.Equal(sample.OriginalHash, Hashing.Sha256File(TestPaths.SamplePbix));
    }

    private ReportAnalysis A
    {
        get
        {
            Assert.SkipUnless(TestPaths.HasSample, "Informe de ejemplo no disponible");
            return sample.Analysis!;
        }
    }

    [Fact]
    public void Targets_UseOnlyPrincipalSecondaryBlackAndDetailBackground()
    {
        var t = SampleUnification.Targets(A);
        Assert.NotEmpty(t);
        var allowed = new[] { SampleUnification.Principal, SampleUnification.Secundario, SampleUnification.TextoValores, SampleUnification.FondoDetalle, SampleUnification.Bordes }
            .Concat(SampleUnification.GamaSeries.Select(c => c.Hex)).ToList();
        Assert.All(t.Values, c => Assert.Contains(c.Hex, allowed));
        // Los tonos de las series siguientes son referencias al principal del tema
        var themed = SampleUnification.ThemeTargets(A);
        Assert.NotEmpty(themed);
        Assert.All(themed.Values, v => Assert.True(v.ColorId >= 4 && v.Percent == 0, v.ToString()));
        Assert.Empty(t.Keys.Intersect(themed.Keys));
        // Las claves son estables: identifican apariciones del informe analizado
        var keys = A.Colors.Select(o => o.StableKey).ToHashSet();
        Assert.All(t.Keys.Concat(themed.Keys), k => Assert.Contains(k, keys));
        // El visual bloqueado conserva sus colores
        Assert.DoesNotContain(A.Colors.Where(o => o.Location.VisualId == SampleUnification.VisualBloqueado), o => t.ContainsKey(o.StableKey) || themed.ContainsKey(o.StableKey));
    }

    [Fact]
    public void OriginalReport_VisualsWithoutPrimary_PaintTheirMainSeriesWithTheClientPrimary()
    {
        // Rebrandeo del informe original (una copia sin unificar): «Promotor» y la nota 5 usan el secundario
        // del informe (#FE9102) en visuales donde no aparece el principal, así que son su serie principal
        var a = A;
        var primary = a.Inventory.Single(e => e.Role == ColorRole.Primary).Hex;
        var secondary = a.Inventory.Single(e => e.Role == ColorRole.Secondary).Hex;
        var cfg = new BrandingConfiguration();
        cfg.ColorMappings.Add(new ColorMapping { Source = primary, Target = "#0A08EA" });
        cfg.ColorMappings.Add(new ColorMapping { Source = secondary, Target = "#08EA54" });
        var plan = PlanBuilder.Build(a, cfg);
        PlannedOperation Op(ChangePlan p, string visualId, string selectorEnd) =>
            p.Operations.Single(o => o.Location.VisualId == visualId && o.Kind == OperationKind.Color && o.Property.EndsWith(selectorEnd, StringComparison.Ordinal));
        Assert.Equal("#0A08EA", Op(plan, "dbf9e71615afed93109c", "Detractor/Promotor · Promotor]").After);
        Assert.Equal(OperationStatus.Apply, Op(plan, "dbf9e71615afed93109c", "Detractor/Promotor · Promotor]").Status);
        Assert.Equal("#0A08EA", Op(plan, "3519aa83fec2fe1bd2d7", "CSAT Score · 5L]").After);
        // La paleta original del tema no es una gama generada: «Detractor» conserva su rojo de estado
        Assert.DoesNotContain(a.Inventory, e => e.IsGeneratedRange);
        // Donde el visual ya usa el principal, el secundario sigue siendo secundario
        Assert.Contains(plan.ToApply, o => o.After.Equals("#08EA54", StringComparison.OrdinalIgnoreCase));
        // Desactivado: comportamiento anterior (color por color)
        cfg.PromoteMainSeries = false;
        Assert.Equal("#08EA54", Op(PlanBuilder.Build(a, cfg), "dbf9e71615afed93109c", "Detractor/Promotor · Promotor]").After);
    }

    [Fact]
    public void Targets_EverySeriesOfAVisualKeepsItsOwnColor()
    {
        var collisions = SampleUnification.FindSeriesCollisions(A, SampleUnification.Targets(A), SampleUnification.ThemeTargets(A));
        foreach (var c in collisions) output.WriteLine(c);
        Assert.Empty(collisions);
    }

    [Fact]
    public void Targets_PaintSeriesByVolumeAndMeasuresByPosition()
    {
        var a = A;
        var t = SampleUnification.Targets(a);
        var themed = SampleUnification.ThemeTargets(a);
        string Final(string visualId, string value) =>
            a.Colors.Where(o => o.Location.VisualId == visualId && o.SeriesValue == value && SampleUnification.IsDataFill(o))
                .Select(o => themed.TryGetValue(o.StableKey, out var tt) ? tt.ToString() : t.GetValueOrDefault(o.StableKey, o.Color!.Value).Hex).Distinct().Single();
        // SALIENTES · Volumen Llamadas semanal: «LL. Contestada» (primera medida) principal, «LL. No Contestada» secundario
        Assert.Equal(SampleUnification.Principal, Final("2f14bf9f69a317095a6f", "INDICADORES.NUM_LLAMADAS_SALIENTES_CONTESTADA"));
        Assert.Equal(SampleUnification.Secundario, Final("2f14bf9f69a317095a6f", "INDICADORES.NUM_LLAMADAS_SALIENTE_NO_CONTESTADA"));
        // ENCUESTAS · Evolutivo NPS / Nota media / Índice de participación: la única serie (la información sobre herramientas no cuenta) en principal
        Assert.Equal(SampleUnification.Principal, Final("645942b177a5da0daf9c", "INDICADORES.NPS"));
        Assert.Equal(SampleUnification.Principal, Final("c49bf52e479063114e55", "INDICADORES.NPS"));
        Assert.Equal(SampleUnification.Principal, Final("e03ed09d16459575a32b", "INDICADORES.%_INDICE_PARTICIPACION"));
        // AUDITORIAS · Evolutivo Auditorias: «Número» (primera medida, color predeterminado) principal y «Nota media» secundario
        Assert.Equal(SampleUnification.Secundario, Final("1f97efcfecb2d98d0b6c", "INDICADORES.NOTA_AUDITORIA_"));
        // PENDIENTE · Tickets Pendientes por Estado: por volumen en el gráfico
        // (Esperando por el cliente > En progreso > Abierta > Esperando la aprobación)
        Assert.Equal(SampleUnification.Principal, Final("0411da37ab8702058020", "Esperando por el cliente"));
        Assert.Equal(SampleUnification.Secundario, Final("0411da37ab8702058020", "En progreso"));
        Assert.Equal(SampleUnification.Tono(2).ToString(), Final("0411da37ab8702058020", "Abierta"));
        Assert.Equal(SampleUnification.Tono(3).ToString(), Final("0411da37ab8702058020", "Esperando la aprobación"));
    }

    [Fact]
    public async Task UnifiedReport_PaintsDataWithPrincipalAndSecondary_AndTextInBlack()
    {
        var a = A;
        var src = TestPaths.CopySample(_dir.Path, "unificar.pbix");
        var r = await new BrandingPipeline(_dir.Sub("work"), null).RunAsync(new BrandingJob
        {
            SourcePath = src, OutputPath = Path.Combine(_dir.Path, "out", "unificado.pbix"), ClientName = "Ejemplo",
            Configuration = SampleUnification.Configuration(a), ValidationLevel = ValidationLevel.Structural,
        }, null, TestContext.Current.CancellationToken);
        foreach (var e in r.Errors) output.WriteLine("E: " + e);
        Assert.True(r.Status == JobStatus.PendingManualValidation, string.Join(" | ", r.Errors));
        output.WriteLine($"Cambios: {r.ModificationCount}");

        var b = ReportAnalyzer.Analyze(ReportLoader.Load(r.OutputPath!));
        output.WriteLine($"Colores: {a.Inventory.Count} → {b.Inventory.Count}");
        foreach (var e in b.Inventory.OrderByDescending(e => e.StyleVisualCount))
            output.WriteLine($"{e.Hex} {ColorInventoryEntry.RoleLabel(e.Role),-10} visuales={e.StyleVisualCount} datos={e.DataVisualCount} condicional={e.HasConditionalUsage}");

        bool Locked(ColorOccurrence o) => o.Location.VisualId == SampleUnification.VisualBloqueado;
        // Datos: principal, secundario o tonos del principal (referencias al tema), salvo el visual bloqueado
        var data = b.Colors.Where(o => SampleUnification.IsDataFill(o) && o.Color is not null && !Locked(o)).ToList();
        Assert.NotEmpty(data);
        Assert.All(data, o => Assert.True((o.Color == P || o.Color == S) && o.Kind != ColorOccurrenceKind.ThemeReference
            || o.Kind == ColorOccurrenceKind.ThemeReference && o.ThemeColorId >= 4 && o.ThemePercent == 0 && SampleUnification.GamaSeries.Contains(o.Color!.Value),
            $"{o.Color?.Hex} ({o.RawValue}) en {o.Location.Describe()} · {o.PropertyLabel}"));
        Assert.Contains(data, o => o.Kind == ColorOccurrenceKind.ThemeReference && o.ThemeColorId >= 4);
        // Valores y etiquetas: negro
        var texts = b.Colors.Where(o => !o.InConditionalFormatting && o.Color is not null && SampleUnification.IsText(o) && !Locked(o)).ToList();
        Assert.NotEmpty(texts);
        Assert.All(texts, o => Assert.True(o.Color!.Value.Hex == SampleUnification.TextoValores, $"{o.Color?.Hex} en {o.Location.Describe()} · {o.PropertyLabel}"));
        // Fuera del formato condicional, de los tonos del principal y de los elementos bloqueados no queda ningún otro color cromático
        var chromatic = b.Inventory.Where(e => !ColorMath.IsNeutral(e.Color, SampleUnification.ChromaThreshold) && e.Color != P && e.Color != S
            && e.Role is not (ColorRole.SeriesRange or ColorRole.Overlay) && e.Occurrences.Any(o => !o.InConditionalFormatting && !Locked(o))).ToList();
        Assert.True(chromatic.Count == 0, "Cromáticos fuera de la paleta: " + string.Join(", ", chromatic.Select(e => e.Hex)));
        // Sin texto negro sobre fondos oscuros: ningún fondo neutro oscuro fuera del menú emergente
        var darkBackgrounds = b.Colors.Where(o => !o.InConditionalFormatting && !o.IsLocked && o.Color is { } c && SampleUnification.IsBackground(o) && ColorMath.IsNeutral(c, SampleUnification.ChromaThreshold) && ColorMath.ToOkLab(c).L < 0.5).ToList();
        Assert.True(darkBackgrounds.Count == 0, "Fondos oscuros: " + string.Join(", ", darkBackgrounds.Select(o => $"{o.Color?.Hex} {o.Location.Describe()} · {o.PropertyLabel}")));
        // El formato condicional queda idéntico
        Assert.Equal(a.Colors.Where(c => c.InConditionalFormatting).Select(c => c.RawValue).Order(), b.Colors.Where(c => c.InConditionalFormatting).Select(c => c.RawValue).Order());
        // Textos sin color propio (p. ej. etiquetas automáticas dentro de las barras): negros desde el tema; el resto del tema se conserva
        var theme = b.CustomTheme!.Root;
        Assert.Equal(SampleUnification.TextoValores, (string?)theme["textClasses"]?["label"]?["color"]);
        Assert.Equal(SampleUnification.TextoValores, (string?)theme["visualStyles"]?["*"]?["*"]?["labels"]?[0]?["color"]?["solid"]?["color"]);
        // Segmentadores: el valor del desplegable («Todas») en el negro de los valores
        Assert.Equal(SampleUnification.TextoValores, (string?)theme["visualStyles"]?["slicer"]?["*"]?["items"]?[0]?["fontColor"]?["solid"]?["color"]);
        Assert.Equal(a.CustomTheme!.Name, b.CustomTheme!.Name);
        Assert.Equal(a.CustomTheme.Root.Select(p => p.Key).Order(), theme.Select(p => p.Key).Except(["textClasses", "visualStyles"]).Order());
        // Etiquetas de datos predeterminadas de los visuales estándar: con color negro explícito (no automático)
        var labelEntries = b.Document.AllVisuals.Where(v => !v.IsCustomVisual && v.Objects?["labels"] is System.Text.Json.Nodes.JsonArray)
            .SelectMany(v => ((System.Text.Json.Nodes.JsonArray)v.Objects!["labels"]!).OfType<System.Text.Json.Nodes.JsonObject>().Where(e => e["selector"] == null).Select(e => (v, props: e["properties"] as System.Text.Json.Nodes.JsonObject)))
            .Where(x => x.props != null && x.v.Id != SampleUnification.VisualBloqueado).ToList();
        Assert.NotEmpty(labelEntries);
        Assert.All(labelEntries, x => Assert.True(x.props!["color"] != null, $"Sin color de etiqueta en {x.v.DisplayLabel}"));
        // Funciones detectadas: principal #FE5B00, secundario #FFBD99, sin acentos
        Assert.Equal(SampleUnification.Principal, b.Inventory.Single(e => e.Role == ColorRole.Primary).Hex);
        Assert.Equal(SampleUnification.Secundario, b.Inventory.Single(e => e.Role == ColorRole.Secondary).Hex);
        Assert.DoesNotContain(b.Inventory, e => e.Role == ColorRole.Accent);
        // Gama de series: los colores de datos 3.º a 12.º del tema, con su función
        var range = b.Inventory.Where(e => e.Role == ColorRole.SeriesRange).ToList();
        Assert.Equal(SampleUnification.GamaSeries.Select(c => c.Hex).Order(), range.Select(e => e.Hex).Order());
        Assert.All(range, e => Assert.True(e.IsGeneratedRange, e.Hex));
        // Fondo translúcido de las tablas de detalle: #7C877C en todas las capas, bloqueado y con su función
        var overlays = b.Colors.Where(o => o.IsOverlayBackground).ToList();
        Assert.True(overlays.Count >= 10, $"Capas detectadas: {overlays.Count}");
        Assert.All(overlays, o => Assert.Equal(SampleUnification.FondoDetalle, o.Color?.Hex));
        var overlayEntry = b.Inventory.Single(e => e.Hex == SampleUnification.FondoDetalle);
        Assert.Equal(ColorRole.Overlay, overlayEntry.Role);
        Assert.True(overlayEntry.IsLocked);
        // «Evolución por competencia»: marcado como bloqueado y con sus colores originales
        var lockedVisual = b.Document.AllVisuals.Single(v => v.Id == SampleUnification.VisualBloqueado);
        Assert.True(lockedVisual.IsColorLocked);
        Assert.Equal(a.Colors.Where(Locked).Select(o => o.RawValue).Order(), b.Colors.Where(Locked).Select(o => o.RawValue).Order());
        Assert.All(b.Colors.Where(Locked), o => Assert.True(o.IsInLockedVisual));
        Assert.Equal(SampleUnification.TextoValores, b.Inventory.Single(e => e.Role == ColorRole.Text).Hex);
        // El color del texto de los valores es exclusivo: no aparece en ningún otro elemento, así que cambiarlo solo afecta a ese texto
        var textEntry = b.Inventory.Single(e => e.Hex == SampleUnification.TextoValores);
        Assert.All(textEntry.Occurrences, o => Assert.True(SampleUnification.IsText(o), $"{o.Location.Describe()} · {o.PropertyLabel}"));
        Assert.DoesNotContain(b.Colors, o => o.Color?.Hex == "#000000" && !Locked(o));
        // Bordes: todos los bordes visibles y los contornos oscuros en el casi negro de los bordes, exclusivo y con su función
        var borders = b.Colors.Where(o => ColorInventoryEntry.IsBorder(o) && !Locked(o) && o.Color is { } c && (!ColorMath.IsNeutral(c, SampleUnification.ChromaThreshold) || ColorMath.ToOkLab(c).L < 0.5)).ToList();
        Assert.NotEmpty(borders);
        Assert.All(borders, o => Assert.True(o.Color!.Value.Hex == SampleUnification.Bordes, $"{o.Color?.Hex} en {o.Location.Describe()} · {o.PropertyLabel}"));
        var borderEntry = b.Inventory.Single(e => e.Hex == SampleUnification.Bordes);
        Assert.Equal(ColorRole.Border, borderEntry.Role);
        Assert.All(borderEntry.Occurrences, o => Assert.True(ColorInventoryEntry.IsBorder(o), $"{o.Location.Describe()} · {o.PropertyLabel}"));
        var shownWithoutColor = b.Document.AllVisuals.Where(v => !v.IsGroup && v.Id != SampleUnification.VisualBloqueado && v.ContainerObjects?["border"] is System.Text.Json.Nodes.JsonArray)
            .SelectMany(v => ((System.Text.Json.Nodes.JsonArray)v.ContainerObjects!["border"]!).OfType<System.Text.Json.Nodes.JsonObject>().Select(e => (v, p: e["properties"] as System.Text.Json.Nodes.JsonObject)))
            .Where(x => x.p != null && (string?)x.p["show"]?["expr"]?["Literal"]?["Value"] == "true" && x.p["color"] == null).ToList();
        Assert.True(shownWithoutColor.Count == 0, "Bordes sin color: " + string.Join(", ", shownWithoutColor.Select(x => x.v.DisplayLabel)));

        // Rebrandear el informe unificado: con la protección semántica activa (predeterminada), el principal y el
        // secundario se sustituyen en todas sus apariciones, aunque haya series con nombres de estado
        var rebrand = new BrandingConfiguration();
        rebrand.ColorMappings.Add(new ColorMapping { Source = SampleUnification.Principal, Target = "#692D35" });
        rebrand.ColorMappings.Add(new ColorMapping { Source = SampleUnification.Secundario, Target = "#C9A2A8" });
        var plan = PlanBuilder.Build(b, rebrand);
        var secondaryOps = plan.Operations.Where(o => o.After.Contains("#C9A2A8", StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.NotEmpty(secondaryOps);
        Assert.DoesNotContain(secondaryOps, o => o.Status == OperationStatus.Protected);
        output.WriteLine($"Rebrandeo: {plan.ApplyCount} cambios, {plan.ProtectedCount} protegidos");
        // Los tonos del principal no se tocan: siguen al principal a través del tema, que sí cambia
        Assert.Contains(plan.Operations, o => o.Kind == OperationKind.ThemeColor && o.After.Contains("#692D35", StringComparison.OrdinalIgnoreCase) && o.Status == OperationStatus.Apply);
        // Elementos bloqueados: la capa translúcida y el visual bloqueado se conservan…
        rebrand.ColorMappings.Add(new ColorMapping { Source = SampleUnification.FondoDetalle, Target = "#333333" });
        foreach (var o in b.Colors.Where(Locked).Select(o => o.Color!.Value.Hex).Distinct().Where(h => h != SampleUnification.FondoDetalle))
            rebrand.ColorMappings.Add(new ColorMapping { Source = o, Target = "#123456" });
        var lockedPlan = PlanBuilder.Build(b, rebrand);
        var lockedOps = lockedPlan.Operations.Where(o => o.After == "#333333" || o.After == "#123456" && o.Location.VisualId == SampleUnification.VisualBloqueado).ToList();
        Assert.NotEmpty(lockedOps);
        Assert.All(lockedOps, o => Assert.Equal(OperationStatus.Protected, o.Status));
        Assert.DoesNotContain(lockedPlan.Operations, o => o.Location.VisualId == SampleUnification.VisualBloqueado && o.Status == OperationStatus.Apply);
        // …salvo que el usuario desbloquee el color
        rebrand.UnlockedColors.Add(SampleUnification.FondoDetalle);
        Assert.Contains(PlanBuilder.Build(b, rebrand).Operations, o => o.After == "#333333" && o.Status == OperationStatus.Apply);
    }

    /// <summary>
    /// Rebrandeo del ejemplo unificado como lo hace la aplicación: principal y secundario nuevos (BRANDSTUDIO_REBRAND="#P,#S")
    /// y la gama de series recalculada; se guarda en BRANDSTUDIO_UNIFIED_OUT para revisarlo en Power BI Desktop.
    /// </summary>
    [Fact(Explicit = true)]
    public async Task RebrandUnifiedSample()
    {
        // BRANDSTUDIO_REBRAND_SRC: otro informe de origen (p. ej. el original), como haría el usuario en la aplicación
        var unified = Environment.GetEnvironmentVariable("BRANDSTUDIO_REBRAND_SRC") is { Length: > 0 } customSrc ? customSrc
            : Path.Combine(Path.GetDirectoryName(TestPaths.SamplePbix)!, "Informe_Ejemplo_Unificado.pbix");
        Assert.SkipUnless(File.Exists(unified), "Falta el ejemplo unificado");
        var pair = (Environment.GetEnvironmentVariable("BRANDSTUDIO_REBRAND") ?? "#0A08EA,#08EA54").Split(',');
        var target = Environment.GetEnvironmentVariable("BRANDSTUDIO_UNIFIED_OUT") ?? Path.Combine(_dir.Path, "rebrand.pbix");
        var src = Path.Combine(_dir.Path, "u.pbix");
        File.Copy(unified, src);
        var b = ReportAnalyzer.Analyze(ReportLoader.Load(src));
        var cfg = new BrandingConfiguration { SlicerTextColor = "#0A0A0A" }; // valores predeterminados de la aplicación
        cfg.ColorMappings.Add(new ColorMapping { Source = b.Inventory.Single(e => e.Role == ColorRole.Primary).Hex, Target = pair[0] });
        cfg.ColorMappings.Add(new ColorMapping { Source = b.Inventory.Single(e => e.Role == ColorRole.Secondary).Hex, Target = pair[1] });
        var range = b.Inventory.Where(e => e.Role == ColorRole.SeriesRange).OrderBy(e => e.ThemeDataColorIndex).ToList();
        var colors = PaletteTools.SeriesRange(ColorValue.Parse(pair[0]), ColorValue.Parse(pair[1]), range.Count);
        for (var i = 0; i < range.Count; i++) cfg.ColorMappings.Add(new ColorMapping { Source = range[i].Hex, Target = colors[i].Hex });
        var r = await new BrandingPipeline(_dir.Sub("rw"), null).RunAsync(new BrandingJob
        {
            SourcePath = src, OutputPath = target, ClientName = "Prueba", Configuration = cfg, ValidationLevel = ValidationLevel.Structural,
        }, null, TestContext.Current.CancellationToken);
        output.WriteLine($"{r.StatusLabel} · {r.ModificationCount} cambios · {r.OutputPath}");
        Assert.True(r.Status == JobStatus.PendingManualValidation, string.Join(" | ", r.Errors));
        var c = ReportAnalyzer.Analyze(ReportLoader.Load(r.OutputPath!));
        if (Environment.GetEnvironmentVariable("BRANDSTUDIO_REBRAND_SRC") is { Length: > 0 }) return; // otro origen: solo se genera para revisarlo
        // No queda ningún naranja en los datos (fuera del visual bloqueado)
        var orange = c.Colors.Where(o => SampleUnification.IsDataFill(o) && o.Location.VisualId != SampleUnification.VisualBloqueado && o.Color is { } col
            && ColorMath.DeltaEOk(col, ColorValue.Parse(SampleUnification.Principal)) < 0.25).ToList();
        Assert.True(orange.Count == 0, string.Join(", ", orange.Select(o => $"{o.Color?.Hex} {o.Location.Describe()}")));
    }

    /// <summary>Genera samples/Informe_Ejemplo_Unificado.pbix (no modifica el original) y lo valida en Power BI Desktop.</summary>
    [Fact(Explicit = true)]
    public async Task GenerateUnifiedSample()
    {
        var a = A;
        var desktop = new PowerBIDesktopService { Log = m => output.WriteLine("[desktop] " + m) };
        var hasDesktop = desktop.Detect().IsInstalled && Environment.GetEnvironmentVariable("BRANDSTUDIO_NO_DESKTOP") != "1";
        // BRANDSTUDIO_UNIFIED_OUT: generar en otra ruta (p. ej. para compararlo antes de sustituir el ejemplo)
        var target = Environment.GetEnvironmentVariable("BRANDSTUDIO_UNIFIED_OUT") is { Length: > 0 } custom ? custom
            : Path.Combine(Path.GetDirectoryName(TestPaths.SamplePbix)!, "Informe_Ejemplo_Unificado.pbix");
        Assert.False(File.Exists(target), "Ya existe " + target + "; elimínelo antes de regenerarlo.");
        var src = TestPaths.CopySample(_dir.Path, "Informe_Ejemplo.pbix");
        var r = await new BrandingPipeline(_dir.Sub("work"), hasDesktop ? desktop : null)
        {
            OnIntervention = req => { output.WriteLine("INTERVENCIÓN: " + req.Title); return Task.FromResult(false); },
        }.RunAsync(new BrandingJob
        {
            SourcePath = src, OutputPath = target, ClientName = "Ejemplo",
            Configuration = SampleUnification.Configuration(a),
            ValidationLevel = hasDesktop ? ValidationLevel.OpenAndSaveInDesktop : ValidationLevel.Structural,
        }, new Progress<JobProgress>(p => output.WriteLine($"{p.Percent:0}% {p.Message}")), TestContext.Current.CancellationToken);
        foreach (var c in r.Checks) output.WriteLine($"[{c.StatusLabel}] {c.Area} · {c.Name}: {c.Detail}");
        foreach (var w in r.Warnings) output.WriteLine("W: " + w);
        foreach (var e in r.Errors) output.WriteLine("E: " + e);
        output.WriteLine($"Estado: {r.StatusLabel} · {r.ModificationCount} cambios · {r.Duration} · {r.OutputPath}");
        Assert.True(r.Status is JobStatus.Validated or JobStatus.CompletedWithWarnings or JobStatus.PendingManualValidation, r.StatusLabel);
        Assert.Equal(target, r.OutputPath);
    }
}
