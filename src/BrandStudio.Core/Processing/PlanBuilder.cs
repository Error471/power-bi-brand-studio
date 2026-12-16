using System.Globalization;
using System.Text.Json.Nodes;
using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.Common;
using BrandStudio.Core.Domain;
using BrandStudio.Core.ImageEngine;
using BrandStudio.Core.PowerBI;
using BrandStudio.Core.PowerBI.Json;
using BrandStudio.Core.TextEngine;
using BrandStudio.Core.Themes;

namespace BrandStudio.Core.Processing;

/// <summary>
/// Genera el plan de cambios (simulación / dry run) a partir del análisis y la configuración.
/// Ninguna operación modifica nada hasta que se invoca <see cref="PlanApplier.Apply"/>.
/// La protección tiene prioridad sobre las sustituciones generales.
/// </summary>
public sealed class PlanBuilder
{
    private readonly ReportAnalysis _a;
    private readonly BrandingConfiguration _cfg;
    private readonly ChangePlan _plan = new();
    private int _seq;

    private readonly HashSet<string> _mainBrandColors;
    private readonly string? _primaryHex, _secondaryHex;

    private PlanBuilder(ReportAnalysis a, BrandingConfiguration cfg)
    {
        _a = a;
        _cfg = cfg;
        // Principal, secundario y gama de series (y sus tonos): colores de marca
        _primaryHex = a.Inventory.FirstOrDefault(e => e.Role == ColorRole.Primary)?.Hex;
        _secondaryHex = a.Inventory.FirstOrDefault(e => e.Role == ColorRole.Secondary)?.Hex;
        // (la gama de series solo si la generó la aplicación: la paleta original de un informe puede incluir colores de estado)
        _mainBrandColors = a.Inventory.Where(e => e.Role is ColorRole.Primary or ColorRole.Secondary or ColorRole.PrimaryShade or ColorRole.SecondaryShade || e.IsGeneratedRange)
            .Select(e => e.Hex).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public static ChangePlan Build(ReportAnalysis analysis, BrandingConfiguration cfg)
    {
        var b = new PlanBuilder(analysis, cfg);
        b.PlanColors();
        b.PlanLabelColor();
        b.PlanBorderColor();
        b.PlanSlicerTextColor();
        b.PlanImages();
        b.PlanTexts();
        b.PlanThemeOverlay();
        b.PlanVisualLocks();
        AssignStableIds(b._plan, cfg);
        return b._plan;
    }

    private string NextId() => $"op{++_seq}";

    /// <summary>Asigna identificadores deterministas (estables entre análisis del mismo informe) y aplica las desactivaciones del usuario.</summary>
    private static void AssignStableIds(ChangePlan plan, BrandingConfiguration cfg)
    {
        var used = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var op in plan.Operations)
        {
            var seed = $"{op.Kind}|{op.Location.PageId}|{op.Location.VisualId}|{op.Property}|{op.Before}|{string.Join(";", op.Authorized.Select(a => a.FileKey + a.Path))}";
            var id = Hashing.Sha256(System.Text.Encoding.UTF8.GetBytes(seed))[..12];
            used[id] = used.GetValueOrDefault(id) + 1;
            if (used[id] > 1) id += "-" + used[id];
            op.Id = id;
            if (cfg.DisabledOperations.Contains(id)) op.Enabled = false;
        }
    }

    /// <summary>Tabla de sustitución: se aplica sobre los valores originales en una sola pasada (sin encadenamientos).</summary>
    public static Dictionary<string, ColorValue> BuildColorMap(BrandingConfiguration cfg)
    {
        var map = new Dictionary<string, ColorValue>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in cfg.ColorMappings.Where(m => m.Enabled))
            if (ColorValue.TryParse(m.Source, out var s) && ColorValue.TryParse(m.Target, out var t) && s.Hex != t.Hex)
                map[s.Hex] = t;
        foreach (var f in cfg.ContrastFixes.Where(m => m.Enabled))
            if (ColorValue.TryParse(f.Source, out var s) && ColorValue.TryParse(f.Target, out var t))
                map[s.Hex] = t;
        return map;
    }

    private (OperationStatus status, string reason) Evaluate(ColorOccurrence o)
    {
        var hex = o.Color?.Hex ?? "";
        var scope = _cfg.Scope;
        if (o.Location.Scope == ElementScope.Theme)
        {
            if (!_cfg.ApplyColorsToTheme) return (OperationStatus.Excluded, "La sustitución en el tema está desactivada.");
        }
        else
        {
            if (!_cfg.ApplyColorsToVisuals) return (OperationStatus.Excluded, "La sustitución en visuales está desactivada.");
            if (o.Location.Scope == ElementScope.Report && !scope.IncludeReportLevelFormatting) return (OperationStatus.Excluded, "Formato de nivel de informe excluido.");
            if (o.Location.PageId != null)
            {
                var page = _a.Document.Pages.First(p => p.Id == o.Location.PageId);
                if (!scope.IsPageIncluded(page)) return (OperationStatus.Excluded, page.IsHidden && !scope.IncludeHiddenPages ? "Página oculta excluida." : "Página excluida.");
                if (o.Location.VisualId != null)
                {
                    var v = page.Visuals.First(x => x.Id == o.Location.VisualId);
                    if (scope.ProtectedVisuals.Contains($"{page.Id}/{v.Id}")) return (OperationStatus.Protected, "Visual protegido.");
                    if (!scope.IsVisualIncluded(page, v)) return (OperationStatus.Excluded, "Visual o tipo de visual excluido.");
                }
            }
            if (scope.ExcludedParts.Contains(o.Part)) return (OperationStatus.Excluded, $"Elemento excluido: {VisualTypeCatalog.GetFormatPartName(o.Part)}.");
            if (scope.ExcludedProperties.Contains($"{o.ObjectName}.{o.PropertyName}") || scope.ExcludedProperties.Contains(o.ObjectName))
                return (OperationStatus.Excluded, $"Propiedad excluida ({o.PropertyLabel}).");
        }
        if (_cfg.ProtectLockedElements && o.IsLocked && !_cfg.UnlockedColors.Contains(hex))
            return (OperationStatus.Protected, o.IsOverlayBackground
                ? "Fondo translúcido de las tablas de detalle: bloqueado."
                : "Visual con los colores bloqueados en el informe.");
        if (_cfg.ProtectedColors.Contains(hex)) return (OperationStatus.Protected, "Color protegido explícitamente.");
        // El principal y el secundario del informe (pintan los datos en más visuales) son colores de marca aunque
        // algunas de sus series tengan nombres de estado: la protección semántica automática no se les aplica
        var unprotected = _cfg.UnprotectedColors.Contains(hex) || _mainBrandColors.Contains(hex);
        if (o.InConditionalFormatting && _cfg.ProtectConditionalFormatting)
            return (OperationStatus.Protected, "Formato condicional protegido.");
        if (!unprotected && _cfg.ProtectSemanticColors)
        {
            if (o.Semantic == SemanticClass.Semantic) return (OperationStatus.Protected, o.SemanticReason);
            if (o.Semantic == SemanticClass.Ambiguous && !_cfg.ConfirmedCorporateColors.Contains(hex))
                return (OperationStatus.Protected, "Clasificación ambigua pendiente de confirmación: " + o.SemanticReason);
        }
        return (OperationStatus.Apply, "");
    }

    private void PlanColors()
    {
        var map = BuildColorMap(_cfg);
        var overrides = _cfg.OccurrenceColorTargets;
        var themeTargets = _cfg.OccurrenceThemeTargets;
        if (map.Count == 0 && overrides.Count == 0 && themeTargets.Count == 0) return;
        var changedThemeSlots = new HashSet<int>();
        // Visuales cuyos datos ya usan el principal (los demás promocionan su serie en secundario al principal)
        var visualsWithPrimary = _a.Colors.Where(x => x.Color?.Hex == _primaryHex && ColorInventoryEntry.IsDataFill(x) && x.Location.VisualId != null)
            .Select(x => x.Location.PageId + "/" + x.Location.VisualId).ToHashSet(StringComparer.Ordinal);
        // Solo cuando el principal y el secundario tienen destino (cambio de marca): si solo cambia uno, color por color
        ColorValue? promoteTarget = _cfg.PromoteMainSeries && _primaryHex != null && _secondaryHex != null && map.ContainsKey(_secondaryHex)
            && map.TryGetValue(_primaryHex, out var mp) ? mp : null;
        var promoted = new HashSet<string>(StringComparer.Ordinal);
        foreach (var o in _a.Colors)
        {
            if (o.Color is not { } c) continue;
            if (themeTargets.Count > 0 && themeTargets.TryGetValue(o.StableKey, out var tt))
            {
                // Tono de un color del tema asignado a esta aparición: el valor pasa a ser una referencia al tema
                if (o.Kind == ColorOccurrenceKind.ThemeReference && o.ThemeColorId == tt.ColorId && o.ThemePercent == tt.Percent) continue;
                if (!o.CanUseThemeColor) continue;
                var (tStatus, tReason) = Evaluate(o);
                var exprPath = o.ExprOwnerPath!;
                _plan.Operations.Add(new PlannedOperation
                {
                    Id = NextId(), Kind = OperationKind.Color, Status = tStatus, Location = o.Location,
                    Property = $"{VisualTypeCatalog.GetFormatPartName(o.Part)} · {o.PropertyLabel}{(o.SelectorSummary != null ? $" [{o.SelectorSummary}]" : "")}",
                    Before = o.Kind == ColorOccurrenceKind.ThemeReference ? $"{o.RawValue} ({c.Hex})" : o.RawValue, After = tt.ToString(), Reason = tStatus == OperationStatus.Apply ? "Tono de un color del tema: sigue al tema si este cambia." : tReason,
                    ApplyAction = tStatus == OperationStatus.Apply ? () => o.ApplyThemeColor(tt.ColorId, tt.Percent) : null,
                    Authorized = [new AuthorizedChange(AuthorizedChange.KeyOf(o.Unit), exprPath)],
                });
                continue;
            }
            ColorValue target;
            if (overrides.Count > 0 && overrides.TryGetValue(o.StableKey, out var ov) && ColorValue.TryParse(ov, out var ovc))
            {
                // Color asignado a esta aparición concreta (una referencia al tema pasa a color fijo aunque hoy coincida:
                // así sigue al color asignado y no al tema)
                if (ovc.Hex == c.Hex && o.Kind != ColorOccurrenceKind.ThemeReference) continue;
                if (o.Kind == ColorOccurrenceKind.ThemeReference && !o.CanReplaceThemeReference) continue;
                target = ovc;
            }
            else
            {
                // Las referencias heredadas del tema cambian a través del tema, no por código
                if (o.Kind == ColorOccurrenceKind.ThemeReference) continue;
                if (!map.TryGetValue(c.Hex, out target)) continue;
                // Serie principal de un visual que no usa el principal: se pinta con el principal del cliente
                if (promoteTarget is { } pt && c.Hex == _secondaryHex && ColorInventoryEntry.IsDataFill(o) && o.Location.VisualId != null
                    && !visualsWithPrimary.Contains(o.Location.PageId + "/" + o.Location.VisualId))
                {
                    target = pt;
                    promoted.Add(o.Id);
                }
            }
            var (status, reason) = Evaluate(o);
            if (status == OperationStatus.Apply && promoted.Contains(o.Id))
                reason = "Serie principal del visual: el visual no usa el color principal, así que su serie en secundario pasa al principal.";
            var key = AuthorizedChange.KeyOf(o.Unit);
            var isTheme = o.Kind == ColorOccurrenceKind.ThemeDefinition;
            var isRef = o.Kind == ColorOccurrenceKind.ThemeReference;
            _plan.Operations.Add(new PlannedOperation
            {
                Id = NextId(), Kind = isTheme ? OperationKind.ThemeColor : OperationKind.Color, Status = status, Location = o.Location,
                Property = isTheme ? o.PropertyName : $"{VisualTypeCatalog.GetFormatPartName(o.Part)} · {o.PropertyLabel}{(o.SelectorSummary != null ? $" [{o.SelectorSummary}]" : "")}",
                Before = isRef ? $"{o.RawValue} ({c.Hex})" : o.RawValue, After = isRef ? target.Hex : target.FormatLike(o.RawValue), Reason = reason,
                ApplyAction = status == OperationStatus.Apply ? () => o.Apply(target) : null,
                Authorized = [new AuthorizedChange(key, isRef ? o.ReplacePath! : o.JsonPath)],
            });
            if (isTheme && status == OperationStatus.Apply && o.ThemeKey != null)
            {
                if (o.ThemeKey.StartsWith("dataColors[", StringComparison.Ordinal) && int.TryParse(o.ThemeKey[11..^1], out var idx)) changedThemeSlots.Add(idx + 2);
                if (o.ThemeKey == "background") changedThemeSlots.Add(0);
                if (o.ThemeKey == "foreground") changedThemeSlots.Add(1);
            }
        }
        if (changedThemeSlots.Count == 0) return;

        // Impacto del cambio de tema sobre elementos excluidos, protegidos o con formato condicional
        foreach (var r in _a.Colors.Where(x => x.Kind == ColorOccurrenceKind.ThemeReference && x.ThemeColorId is { } id && changedThemeSlots.Contains(id)))
        {
            var (status, _) = Evaluate(r);
            var mustPreserve = status is OperationStatus.Excluded or OperationStatus.Protected;
            if (!mustPreserve) continue;
            var exprObj = FindExprOwner(r);
            if (_cfg.FreezeThemeReferencesInProtectedElements && r.ThemePercent == 0 && r.Color is { } orig && exprObj != null)
            {
                var key = AuthorizedChange.KeyOf(r.Unit);
                _plan.Operations.Add(new PlannedOperation
                {
                    Id = NextId(), Kind = OperationKind.ThemeFreeze, Status = OperationStatus.Apply, Location = r.Location,
                    Property = r.PropertyLabel, Before = r.RawValue, After = orig.Hex,
                    Reason = r.InConditionalFormatting
                        ? "La regla condicional usa un color del tema que cambia: se fija su color actual para conservar su apariencia."
                        : "El elemento excluido usa un color del tema que cambia: se fija su color actual para conservar su apariencia.",
                    ApplyAction = () =>
                    {
                        exprObj.Remove("ThemeDataColor");
                        exprObj["Literal"] = new JsonObject { ["Value"] = PbiExpr.EncodeStringLiteral(orig.Hex) };
                        r.Unit.MarkDirty();
                    },
                    Authorized = [new AuthorizedChange(key, exprObj.GetPath())],
                });
            }
            else
            {
                _plan.Warnings.Add(new PlanWarning(r.InConditionalFormatting ? WarningSeverity.Warning : WarningSeverity.Info,
                    $"{r.Location.Describe()}: usa el color del tema {r.RawValue}, que cambiará; su apariencia no se puede conservar automáticamente.", r.Location));
            }
        }
        // Visuales excluidos que heredan la paleta sin colores explícitos
        if (changedThemeSlots.Any(s => s >= 2))
        {
            var inheritCount = 0;
            foreach (var page in _a.Document.Pages)
                foreach (var v in page.Visuals.Where(v => !v.IsGroup && !_cfg.Scope.IsVisualIncluded(page, v)))
                {
                    var cat = VisualTypeCatalog.GetCategory(v.VisualType, v.IsCustomVisual);
                    var isChart = cat is VisualCategory.BarChart or VisualCategory.ColumnChart or VisualCategory.PieChart or VisualCategory.LineChart or VisualCategory.AreaChart or VisualCategory.ComboChart or VisualCategory.Scatter or VisualCategory.Funnel or VisualCategory.Treemap or VisualCategory.Waterfall or VisualCategory.Ribbon or VisualCategory.Map;
                    if (isChart && v.Objects?["dataPoint"] is null) inheritCount++;
                }
            if (inheritCount > 0)
                _plan.Warnings.Add(new PlanWarning(WarningSeverity.Warning,
                    $"{inheritCount} visual(es) excluido(s) heredan la paleta de colores del tema sin colores explícitos: su apariencia cambiará al modificar el tema. Desactive la sustitución en el tema si deben conservarse exactamente."));
        }
    }

    private static JsonObject? FindExprOwner(ColorOccurrence r)
    {
        // r.JsonPath apunta al objeto ThemeDataColor; su padre es el objeto "expr" (o equivalente)
        var node = r.Unit.Root;
        var target = Navigate(node, r.JsonPath);
        return target?.Parent as JsonObject;
    }

    internal static JsonNode? Navigate(JsonNode root, string path)
    {
        if (path == "$") return root;
        var current = root;
        var i = 1;
        while (i < path.Length && current != null)
        {
            if (path[i] == '.')
            {
                var j = i + 1;
                while (j < path.Length && path[j] != '.' && path[j] != '[') j++;
                current = (current as JsonObject)?[path[(i + 1)..j]];
                i = j;
            }
            else if (path[i] == '[')
            {
                var j = path.IndexOf(']', i);
                var inner = path[(i + 1)..j];
                if (inner.StartsWith('\''))
                    current = (current as JsonObject)?[inner.Trim('\'')];
                else
                    current = int.TryParse(inner, out var idx) && current is JsonArray arr && idx < arr.Count ? arr[idx] : null;
                i = j + 1;
            }
            else return null;
        }
        return current;
    }

    private void PlanImages()
    {
        foreach (var rep in _cfg.Images.Where(i => i.Enabled))
        {
            var asset = _a.Images.FirstOrDefault(x => x.Resource.Name == rep.ResourceName);
            var loc = new ElementLocation { Scope = ElementScope.Resource };
            if (asset is null)
            {
                _plan.Warnings.Add(new PlanWarning(WarningSeverity.Warning, $"No se encontró el recurso de imagen «{rep.ResourceName}» en este informe."));
                continue;
            }
            if (rep.NewImage is null or { Length: 0 })
            {
                _plan.Warnings.Add(new PlanWarning(WarningSeverity.Warning, $"No se ha seleccionado imagen de sustitución para «{rep.ResourceName}»."));
                continue;
            }
            ImageMetadata newMeta;
            try { newMeta = ImageInspector.Inspect(rep.NewImage); }
            catch (BrandStudioException ex)
            {
                _plan.Operations.Add(new PlannedOperation { Id = NextId(), Kind = OperationKind.Image, Status = OperationStatus.Unsupported, Location = loc, Property = asset.Name, Reason = ex.Message });
                continue;
            }
            var authorizedRefs = new List<ImageReference>();
            foreach (var r in asset.References)
            {
                var included = r.Visual != null && r.Page != null ? _cfg.Scope.IsVisualIncluded(r.Page, r.Visual) : r.Page == null || _cfg.Scope.IsPageIncluded(r.Page);
                if (included && !rep.ExcludedReferences.Contains(r.JsonPath)) authorizedRefs.Add(r);
                else _plan.Operations.Add(new PlannedOperation { Id = NextId(), Kind = OperationKind.Image, Status = OperationStatus.Excluded, Location = r.Location, Property = asset.Name, Before = asset.Name, Reason = "Referencia excluida: conservará la imagen original." });
            }
            if (asset.References.Count > 0 && authorizedRefs.Count == 0) continue;

            // Composición: lienzo con las dimensiones del recurso original (no se deforma el logotipo)
            var origMeta = asset.Metadata;
            var cw = origMeta?.Width ?? newMeta.Width; var ch = origMeta?.Height ?? newMeta.Height;
            var newIsSvg = newMeta.Format == ImageFormat.Svg;
            byte[] content;
            string ext;
            try
            {
                if (newIsSvg) { content = LogoComposer.ComposeSvg(rep.NewImage, cw, ch, rep.Placement); ext = ".svg"; }
                else { content = LogoComposer.ComposeRaster(rep.NewImage, cw, ch, rep.Placement); ext = ".png"; }
            }
            catch (Exception ex) when (ex is BrandStudioException or InvalidOperationException or NotSupportedException)
            {
                _plan.Operations.Add(new PlannedOperation { Id = NextId(), Kind = OperationKind.Image, Status = OperationStatus.Unsupported, Location = loc, Property = asset.Name, Reason = $"No se pudo preparar la imagen: {ex.Message}" });
                continue;
            }
            var origExt = Path.GetExtension(asset.Resource.Name).ToLowerInvariant();
            var sameKind = origExt == ext || (ext == ".png" && origMeta?.Format == ImageFormat.Png);
            var allAuthorized = authorizedRefs.Count == asset.References.Count;
            var doc = _a.Document;
            if (sameKind && allAuthorized)
            {
                var filePath = asset.Resource.FilePath;
                _plan.Operations.Add(new PlannedOperation
                {
                    Id = NextId(), Kind = OperationKind.Image, Status = OperationStatus.Apply, Location = loc, Property = asset.Name,
                    Before = $"{origMeta?.FormatName} {cw}×{ch}", After = $"{rep.NewImageFileName ?? "nueva imagen"} ajustada a {cw}×{ch}",
                    Reason = $"Sustitución en {asset.ReferenceCount} referencia(s) de {asset.PageNames.Count} página(s).",
                    ApplyAction = () => doc.Files.Write(filePath, content),
                    Authorized = [new AuthorizedChange(filePath, "")],
                });
            }
            else
            {
                var stem = PathSafety.SanitizeFileName(Path.GetFileNameWithoutExtension(asset.Resource.Name));
                var newName = $"{stem}_brand{Guid.NewGuid().ToString("N")[..8]}{ext}";
                var newPath = $"StaticResources/{asset.Resource.PackageName}/{newName}";
                var (regAuth, register) = PrepareResourceRegistration(doc, asset.Resource.PackageName, newName);
                var refs = authorizedRefs.ToList();
                var auth = new List<AuthorizedChange> { new(newPath, ""), regAuth };
                auth.AddRange(refs.Select(r => new AuthorizedChange(AuthorizedChange.KeyOf(r.Unit), r.ItemNode.GetPath() + ".ItemName")));
                _plan.Operations.Add(new PlannedOperation
                {
                    Id = NextId(), Kind = OperationKind.ImageResourceCopy, Status = OperationStatus.Apply, Location = loc, Property = asset.Name, Before = asset.Name, After = newName,
                    Reason = !allAuthorized ? "Recurso compartido con elementos excluidos: se crea una copia independiente y solo se actualizan las referencias autorizadas."
                        : "El formato cambia: se registra un recurso nuevo con la extensión adecuada.",
                    ApplyAction = () =>
                    {
                        doc.Files.Write(newPath, content);
                        register();
                        foreach (var r in refs) { r.ItemNode["ItemName"] = newName; r.Unit.MarkDirty(); }
                    },
                    Authorized = auth,
                });
            }
            // Geometría del visual (solo si el usuario lo pide)
            if (!rep.Placement.KeepVisualGeometry)
            {
                foreach (var r in authorizedRefs.Where(r => r.Visual?.PositionNode != null && r.Usage == ImageUsage.ImageVisual))
                {
                    var pos = r.Visual!.PositionNode!;
                    var changes = new List<(string k, double v)>();
                    if (rep.Placement.X is { } x) changes.Add(("x", x));
                    if (rep.Placement.Y is { } y) changes.Add(("y", y));
                    if (rep.Placement.Width is { } w && w > 0) changes.Add(("width", w));
                    if (rep.Placement.Height is { } h && h > 0) changes.Add(("height", h));
                    if (changes.Count == 0) continue;
                    var unit = r.Unit;
                    _plan.Operations.Add(new PlannedOperation
                    {
                        Id = NextId(), Kind = OperationKind.Position, Status = OperationStatus.Apply, Location = r.Location, Property = "Posición y tamaño",
                        Before = $"x={r.Visual.Position.X:0} y={r.Visual.Position.Y:0} {r.Visual.Position.Width:0}×{r.Visual.Position.Height:0}",
                        After = string.Join(" ", changes.Select(c => $"{c.k}={c.v.ToString("0", CultureInfo.InvariantCulture)}")),
                        ApplyAction = () => { foreach (var (k, v) in changes) pos[k] = v; unit.MarkDirty(); },
                        Authorized = changes.Select(c => new AuthorizedChange(AuthorizedChange.KeyOf(unit), pos.GetPath() + "." + c.k)).ToList(),
                    });
                }
            }
            if (newMeta.Format == ImageFormat.Jpeg)
                _plan.Warnings.Add(new PlanWarning(WarningSeverity.Info, $"La imagen para «{asset.Name}» es JPEG (sin transparencia): se compone sobre fondo transparente, pero su propio fondo se conservará."));
        }
    }

    /// <summary>Prepara el registro de un recurso nuevo en el paquete de recursos del informe.</summary>
    private static (AuthorizedChange, Action) PrepareResourceRegistration(ReportDocument doc, string packageName, string newName)
    {
        var unit = doc.ReportUnit;
        var root = (JsonObject)unit.Root;
        var legacy = doc.Format == ReportFormat.PbirLegacy;
        if (root["resourcePackages"] is not JsonArray packages)
        {
            packages = new JsonArray();
            root["resourcePackages"] = packages;
        }
        var key = AuthorizedChange.KeyOf(unit);
        var auth = new AuthorizedChange(key, packages.GetPath());
        return (auth, () =>
        {
            JsonObject? pkg = null;
            foreach (var p in packages.OfType<JsonObject>())
            {
                var inner = legacy ? p["resourcePackage"] as JsonObject : p;
                if (inner?["name"]?.GetValue<string>() == packageName) { pkg = inner; break; }
            }
            if (pkg is null)
            {
                pkg = legacy
                    ? new JsonObject { ["name"] = packageName, ["type"] = 1, ["items"] = new JsonArray(), ["disabled"] = false }
                    : new JsonObject { ["name"] = packageName, ["type"] = "RegisteredResources", ["items"] = new JsonArray() };
                packages.Add(legacy ? new JsonObject { ["resourcePackage"] = pkg } : pkg);
            }
            if (pkg["items"] is not JsonArray items) { items = new JsonArray(); pkg["items"] = items; }
            items.Add(legacy
                ? new JsonObject { ["type"] = 100, ["path"] = newName, ["name"] = newName }
                : new JsonObject { ["name"] = newName, ["path"] = newName, ["type"] = "Image" });
            unit.MarkDirty();
        });
    }

    private void PlanTexts()
    {
        if (_cfg.TextRules.Count == 0) return;
        var matches = TextReplacer.FindMatches(_a.Texts.Where(t => _cfg.IncludePageNamesInText || t.Kind != TextKind.PageName).ToList(), _cfg.TextRules);
        foreach (var m in matches)
        {
            var o = m.Occurrence;
            var status = OperationStatus.Apply;
            var reason = "";
            if (_cfg.DeselectedTextMatches.Contains(o.StableKey)) { status = OperationStatus.Excluded; reason = "Coincidencia deseleccionada."; }
            else if (o.Location.PageId != null)
            {
                var page = _a.Document.Pages.First(p => p.Id == o.Location.PageId);
                if (!_cfg.Scope.IsPageIncluded(page)) { status = OperationStatus.Excluded; reason = "Página excluida."; }
                else if (o.Visual != null && !_cfg.Scope.IsVisualIncluded(page, o.Visual)) { status = OperationStatus.Excluded; reason = "Visual excluido."; }
                else if (_cfg.Scope.ExcludedParts.Contains(FormatPart.Text) && o.Kind == TextKind.TextBox) { status = OperationStatus.Excluded; reason = "Textos excluidos."; }
                else if (_cfg.Scope.ExcludedParts.Contains(FormatPart.Titles) && o.Kind == TextKind.VisualTitle) { status = OperationStatus.Excluded; reason = "Títulos excluidos."; }
            }
            var newText = m.NewText;
            _plan.Operations.Add(new PlannedOperation
            {
                Id = NextId(), Kind = o.Kind == TextKind.PageName ? OperationKind.PageName : OperationKind.Text, Status = status, Location = o.Location,
                Property = TextOccurrence.KindLabel(o.Kind), Before = m.OriginalText, After = newText, Reason = reason,
                ApplyAction = status == OperationStatus.Apply ? () => o.Apply(newText) : null,
                Authorized = [new AuthorizedChange(AuthorizedChange.KeyOf(o.Unit), o.Container.GetPath() + (o.IsLiteral ? "" : "." + o.Key))],
            });
            if (m.OverflowRisk && status == OperationStatus.Apply)
                _plan.Warnings.Add(new PlanWarning(WarningSeverity.Warning, $"Posible desbordamiento de texto en {o.Location.Describe()}: {m.OverflowReason}", o.Location));
        }
    }

    /// <summary>
    /// Etiquetas de datos sin color propio: Power BI elige su color automáticamente (por ejemplo, blanco dentro de las barras)
    /// sin atender al tema. Si se configura <see cref="BrandingConfiguration.DataLabelColor"/>, se fija ese color en las
    /// etiquetas predeterminadas (sin selector) de los visuales que las definen; las que ya tienen color se tratan como
    /// cualquier otro color. Los visuales personalizados no se modifican.
    /// </summary>
    private void PlanLabelColor()
    {
        if (string.IsNullOrWhiteSpace(_cfg.DataLabelColor) || !ColorValue.TryParse(_cfg.DataLabelColor, out var color)) return;
        var scope = _cfg.Scope;
        foreach (var page in _a.Document.Pages)
            foreach (var v in page.Visuals)
            {
                if (v.IsGroup || v.IsCustomVisual || v.Objects?["labels"] is not JsonArray entries) continue;
                for (var i = 0; i < entries.Count; i++)
                {
                    if (entries[i] is not JsonObject entry || entry["selector"] != null || entry["properties"] is not JsonObject props) continue;
                    // «detailColor» solo donde el visual usa etiquetas de detalle (p. ej. «porcentaje del total»)
                    var usesDetail = props.Any(p => p.Key.StartsWith("detail", StringComparison.OrdinalIgnoreCase) || p.Key.Equals("enableDetailDataLabel", StringComparison.OrdinalIgnoreCase));
                    var missing = new[] { "color", "detailColor" }.Where(p => props[p] == null && (p == "color" || usesDetail)).ToList();
                    if (missing.Count == 0) continue;
                    var loc = ElementLocation.ForVisual(page, v);
                    var (status, reason) = !scope.IsPageIncluded(page) ? (OperationStatus.Excluded, "Página excluida.")
                        : scope.ProtectedVisuals.Contains($"{page.Id}/{v.Id}") ? (OperationStatus.Protected, "Visual protegido.")
                        : _cfg.ProtectLockedElements && v.IsColorLocked ? (OperationStatus.Protected, "Visual con los colores bloqueados en el informe.")
                        : !scope.IsVisualIncluded(page, v) ? (OperationStatus.Excluded, "Visual o tipo de visual excluido.")
                        : scope.ExcludedParts.Contains(FormatPart.DataLabels) ? (OperationStatus.Excluded, "Elemento excluido: etiquetas de datos.")
                        : (OperationStatus.Apply, "Las etiquetas usaban el color automático de Power BI.");
                    var unit = v.Unit;
                    _plan.Operations.Add(new PlannedOperation
                    {
                        Id = NextId(), Kind = OperationKind.Color, Status = status, Location = loc,
                        Property = $"{VisualTypeCatalog.GetFormatPartName(FormatPart.DataLabels)} · labels.{string.Join("/", missing)}",
                        Before = "Automático", After = color.Hex, Reason = reason,
                        ApplyAction = status == OperationStatus.Apply ? () =>
                        {
                            foreach (var p in missing)
                                props[p] = new JsonObject { ["solid"] = new JsonObject { ["color"] = new JsonObject { ["expr"] = new JsonObject { ["Literal"] = new JsonObject { ["Value"] = PbiExpr.EncodeStringLiteral(color.Hex) } } } } };
                            unit.MarkDirty();
                        } : null,
                        Authorized = [new AuthorizedChange(AuthorizedChange.KeyOf(unit), props.GetPath())],
                    });
                }
            }
    }

    /// <summary>
    /// Bordes visibles sin color propio: Power BI los pinta con el primer plano del tema, el mismo que el texto. Fijarles un
    /// color separa los bordes del texto de los valores.
    /// </summary>
    private void PlanBorderColor()
    {
        if (string.IsNullOrWhiteSpace(_cfg.BorderColor) || !ColorValue.TryParse(_cfg.BorderColor, out var color)) return;
        var scope = _cfg.Scope;
        foreach (var page in _a.Document.Pages)
            foreach (var v in page.Visuals)
            {
                if (v.IsGroup || v.ContainerObjects?["border"] is not JsonArray entries) continue;
                foreach (var entry in entries.OfType<JsonObject>())
                {
                    if (entry["selector"] != null || entry["properties"] is not JsonObject props || props["color"] != null) continue;
                    if (!(props["show"]?["expr"]?["Literal"]?["Value"] is JsonValue sv && sv.TryGetValue<string>(out var show) && show == "true")) continue;
                    var loc = ElementLocation.ForVisual(page, v);
                    var (status, reason) = !scope.IsPageIncluded(page) ? (OperationStatus.Excluded, "Página excluida.")
                        : scope.ProtectedVisuals.Contains($"{page.Id}/{v.Id}") ? (OperationStatus.Protected, "Visual protegido.")
                        : _cfg.ProtectLockedElements && v.IsColorLocked ? (OperationStatus.Protected, "Visual con los colores bloqueados en el informe.")
                        : !scope.IsVisualIncluded(page, v) ? (OperationStatus.Excluded, "Visual o tipo de visual excluido.")
                        : scope.ExcludedParts.Contains(FormatPart.Borders) ? (OperationStatus.Excluded, "Elemento excluido: bordes.")
                        : (OperationStatus.Apply, "El borde usaba el color de primer plano del tema (el del texto).");
                    var unit = v.Unit;
                    _plan.Operations.Add(new PlannedOperation
                    {
                        Id = NextId(), Kind = OperationKind.Color, Status = status, Location = loc,
                        Property = $"{VisualTypeCatalog.GetFormatPartName(FormatPart.Borders)} · border.color",
                        Before = "Primer plano del tema", After = color.Hex, Reason = reason,
                        ApplyAction = status == OperationStatus.Apply ? () =>
                        {
                            props["color"] = new JsonObject { ["solid"] = new JsonObject { ["color"] = new JsonObject { ["expr"] = new JsonObject { ["Literal"] = new JsonObject { ["Value"] = PbiExpr.EncodeStringLiteral(color.Hex) } } } } };
                            unit.MarkDirty();
                        } : null,
                        Authorized = [new AuthorizedChange(AuthorizedChange.KeyOf(unit), props.GetPath())],
                    });
                }
            }
    }

    /// <summary>
    /// Texto de los segmentadores sin color propio (valor del desplegable, como «Todas», y elementos de la lista): Power BI
    /// usa el color de primer plano del tema; se fija el color pedido. Los que ya tienen color propio no se tocan.
    /// </summary>
    private void PlanSlicerTextColor()
    {
        if (string.IsNullOrWhiteSpace(_cfg.SlicerTextColor) || !ColorValue.TryParse(_cfg.SlicerTextColor, out var color)) return;
        var scope = _cfg.Scope;
        foreach (var page in _a.Document.Pages)
            foreach (var v in page.Visuals)
            {
                if (v.IsGroup || v.IsCustomVisual || !v.VisualType.Equals("slicer", StringComparison.OrdinalIgnoreCase) || v.Objects is not JsonObject objects) continue;
                var items = objects["items"] as JsonArray;
                var entry = items?.OfType<JsonObject>().FirstOrDefault(e => e["selector"] == null);
                var props = entry?["properties"] as JsonObject;
                if (props?["fontColor"] != null) continue;
                var loc = ElementLocation.ForVisual(page, v);
                var (status, reason) = !scope.IsPageIncluded(page) ? (OperationStatus.Excluded, "Página excluida.")
                    : scope.ProtectedVisuals.Contains($"{page.Id}/{v.Id}") ? (OperationStatus.Protected, "Visual protegido.")
                    : _cfg.ProtectLockedElements && v.IsColorLocked ? (OperationStatus.Protected, "Visual con los colores bloqueados en el informe.")
                    : !scope.IsVisualIncluded(page, v) ? (OperationStatus.Excluded, "Visual o tipo de visual excluido.")
                    : scope.ExcludedParts.Contains(FormatPart.Text) ? (OperationStatus.Excluded, "Elemento excluido: texto.")
                    : (OperationStatus.Apply, "El segmentador usaba el color de primer plano del tema.");
                var unit = v.Unit;
                // Ruta autorizada: el objeto de propiedades existente o, si falta, la lista «items» (o «objects» si tampoco existe)
                var path = props?.GetPath() ?? items?.GetPath() ?? objects.GetPath() + ".items";
                _plan.Operations.Add(new PlannedOperation
                {
                    Id = NextId(), Kind = OperationKind.Color, Status = status, Location = loc,
                    Property = $"{VisualTypeCatalog.GetFormatPartName(FormatPart.Text)} · items.fontColor",
                    Before = "Primer plano del tema", After = color.Hex, Reason = reason,
                    ApplyAction = status == OperationStatus.Apply ? () =>
                    {
                        var p = props;
                        if (p is null)
                        {
                            var arr = objects["items"] as JsonArray;
                            if (arr is null) objects["items"] = arr = [];
                            var e = arr.OfType<JsonObject>().FirstOrDefault(x => x["selector"] == null);
                            if (e is null) arr.Add(e = new JsonObject());
                            if (e["properties"] is not JsonObject ep) e["properties"] = ep = new JsonObject();
                            p = ep;
                        }
                        p["fontColor"] = new JsonObject { ["solid"] = new JsonObject { ["color"] = new JsonObject { ["expr"] = new JsonObject { ["Literal"] = new JsonObject { ["Value"] = PbiExpr.EncodeStringLiteral(color.Hex) } } } } };
                        unit.MarkDirty();
                    } : null,
                    Authorized = [new AuthorizedChange(AuthorizedChange.KeyOf(unit), path)],
                });
            }
    }

    /// <summary>Marca en el informe generado los visuales cuyos colores deben quedar bloqueados (anotación de PBIR).</summary>
    private void PlanVisualLocks()
    {
        foreach (var key in _cfg.LockVisualColors)
        {
            var parts = key.Split('/');
            if (parts.Length != 2) continue;
            var page = _a.Document.Pages.FirstOrDefault(p => p.Id == parts[0]);
            var v = page?.Visuals.FirstOrDefault(x => x.Id == parts[1]);
            if (page is null || v is null || v.IsColorLocked) continue;
            var loc = ElementLocation.ForVisual(page, v);
            if (!v.SupportsAnnotations)
            {
                _plan.Operations.Add(new PlannedOperation
                {
                    Id = NextId(), Kind = OperationKind.VisualLock, Status = OperationStatus.Unsupported, Location = loc, Property = "annotations",
                    Reason = "El formato PBIR-Legacy no admite anotaciones en los visuales: el bloqueo no se puede guardar en el informe.",
                });
                continue;
            }
            var root = v.Root;
            var unit = v.Unit;
            var path = root["annotations"] is JsonArray existing ? existing.GetPath() : (root.GetPath() is "$" or "" ? "$.annotations" : root.GetPath() + ".annotations");
            _plan.Operations.Add(new PlannedOperation
            {
                Id = NextId(), Kind = OperationKind.VisualLock, Status = OperationStatus.Apply, Location = loc, Property = "annotations",
                Before = "Sin bloqueo", After = "Colores bloqueados", Reason = "Los colores del visual quedan bloqueados para las próximas personalizaciones.",
                ApplyAction = () =>
                {
                    if (root["annotations"] is not JsonArray arr) root["annotations"] = arr = [];
                    arr.Add(new JsonObject { ["name"] = VisualInfo.ColorLockAnnotation, ["value"] = "true" });
                    unit.MarkDirty();
                },
                Authorized = [new AuthorizedChange(AuthorizedChange.KeyOf(unit), path)],
            });
        }
    }

    private void PlanThemeOverlay()
    {
        if (string.IsNullOrWhiteSpace(_cfg.ThemeOverlayJson)) return;
        var loc = new ElementLocation { Scope = ElementScope.Theme };
        ThemeDocument overlay;
        try { overlay = ThemeDocument.Parse(_cfg.ThemeOverlayJson); }
        catch (BrandStudioException ex)
        {
            _plan.Operations.Add(new PlannedOperation { Id = NextId(), Kind = OperationKind.ThemeOverlay, Status = OperationStatus.Unsupported, Location = loc, Reason = ex.Message });
            return;
        }
        if (_a.CustomTheme is null || _a.CustomThemeUnit is null)
        {
            _plan.Operations.Add(new PlannedOperation
            {
                Id = NextId(), Kind = OperationKind.ThemeOverlay, Status = OperationStatus.Unsupported, Location = loc, Property = overlay.Name,
                Reason = "El informe no tiene un tema personalizado registrado. Aplique el tema exportado desde Power BI Desktop (Ver › Temas › Buscar temas).",
            });
            return;
        }
        var unit = _a.CustomThemeUnit;
        var theme = _a.CustomTheme;
        // Los colores semánticos del tema se conservan si la protección está activa
        var protectedKeys = _cfg.ProtectSemanticColors ? ThemeDocument.SemanticKeys.Where(k => overlay.Root[k] != null && theme.Root[k] != null).ToList() : [];
        foreach (var k in protectedKeys) overlay.Root.Remove(k);
        _plan.Operations.Add(new PlannedOperation
        {
            Id = NextId(), Kind = OperationKind.ThemeOverlay, Status = OperationStatus.Apply, Location = loc, Property = theme.Name, Before = theme.Name, After = overlay.Name,
            Reason = protectedKeys.Count > 0 ? $"Se conservan los colores semánticos del tema: {string.Join(", ", protectedKeys)}." : "Se combinan las propiedades del tema; el resto se conserva.",
            ApplyAction = () =>
            {
                var merged = ThemeValidator.Merge(theme, overlay);
                foreach (var key in theme.Root.Select(p => p.Key).ToList()) theme.Root.Remove(key);
                foreach (var (k, v) in merged.Root.ToList()) theme.Root[k] = v?.DeepClone();
                unit.MarkDirty();
            },
            Authorized = [new AuthorizedChange(unit.FilePath, "")],
        });
    }
}

/// <summary>Aplica las operaciones autorizadas del plan y devuelve el conjunto de cambios permitidos para la validación.</summary>
public static class PlanApplier
{
    public static List<AuthorizedChange> Apply(ChangePlan plan, ReportDocument doc)
    {
        var authorized = new List<AuthorizedChange>();
        foreach (var op in plan.ToApply)
        {
            op.ApplyAction?.Invoke();
            authorized.AddRange(op.Authorized);
        }
        doc.Commit();
        return authorized;
    }
}
