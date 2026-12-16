using System.Text.Json.Nodes;
using BrandStudio.Core.Common;
using BrandStudio.Core.PowerBI.Json;

namespace BrandStudio.Core.PowerBI.Pbir;

/// <summary>
/// Adaptador del formato heredado PBIR-Legacy (archivo Report/Layout en UTF-16LE).
/// La configuración de páginas y visuales se almacena como cadenas JSON que se analizan como unidades incrustadas.
/// </summary>
public static class LegacyLayoutAdapter
{
    public const string LayoutPath = "Layout";

    public static bool CanRead(ReportFileSet files) => files.Exists(LayoutPath);

    public static ReportDocument Read(ReportFileSet files, string name, SourceKind source)
    {
        var layoutUnit = JsonUnit.Load(files, LayoutPath);
        var layout = layoutUnit.Root as JsonObject ?? throw new BrandStudioException(ErrorCode.CorruptFile, "Layout no es un objeto JSON.");
        var reportConfigUnit = Embedded(layoutUnit, layout, "config");
        var reportConfig = reportConfigUnit?.Root as JsonObject;
        var doc = new ReportDocument
        {
            Name = name, Format = ReportFormat.PbirLegacy, Source = source, FormatVersion = reportConfig?["version"]?.ToString(), Files = files,
            ReportUnit = layoutUnit, ReportObjects = reportConfig?["objects"] as JsonObject,
        };
        doc.AllUnits.Add(layoutUnit);
        if (reportConfigUnit != null) doc.AllUnits.Add(reportConfigUnit);

        if (layout["publicCustomVisuals"] is JsonArray pcv)
            doc.PublicCustomVisuals.AddRange(pcv.Select(x => x?.GetValue<string>() ?? "").Where(x => x.Length > 0));

        if (layout["resourcePackages"] is JsonArray packages)
        {
            foreach (var wrapper in packages.OfType<JsonObject>())
            {
                var pkg = wrapper["resourcePackage"] as JsonObject ?? wrapper;
                var pkgName = pkg["name"]?.GetValue<string>() ?? "";
                if (pkg["items"] is not JsonArray items) continue;
                foreach (var it in items.OfType<JsonObject>())
                {
                    var itemName = it["name"]?.GetValue<string>() ?? "";
                    var path = it["path"]?.GetValue<string>() ?? itemName;
                    var rel = $"StaticResources/{pkgName}/{path}";
                    if (!PathSafety.IsSafeRelativePath(rel)) { doc.Warnings.Add($"Recurso con ruta no permitida ignorado: {itemName}"); continue; }
                    var t = it["type"]?.ToString() ?? "";
                    var type = t switch { "100" => "Image", "202" => "CustomTheme", "201" => "BaseTheme", _ => t };
                    doc.Resources.Add(new ResourceItem { Name = itemName, FilePath = rel, Type = type, PackageName = pkgName });
                }
            }
        }

        var tc = reportConfig?["themeCollection"] as JsonObject;
        var baseName = tc?["baseTheme"]?["name"]?.GetValue<string>();
        var customName = tc?["customTheme"]?["name"]?.GetValue<string>();
        doc.Theme = new ThemeReference
        {
            BaseThemeName = baseName,
            CustomThemeName = customName,
            CustomThemePath = customName is null ? null : doc.Resources.FirstOrDefault(r => r.Name == customName && r.IsCustomTheme)?.FilePath
                ?? doc.Resources.FirstOrDefault(r => r.Name == customName)?.FilePath,
            BaseThemePath = baseName is null ? null : doc.Resources.FirstOrDefault(r => r.Name.StartsWith(baseName, StringComparison.OrdinalIgnoreCase))?.FilePath,
        };

        if (layout["sections"] is not JsonArray sections) return doc;
        var order = 0;
        foreach (var section in sections.OfType<JsonObject>().OrderBy(s => s["ordinal"]?.GetValue<int>() ?? 0))
        {
            var pageId = section["name"]?.GetValue<string>() ?? $"section{order}";
            var sectionConfig = Embedded(layoutUnit, section, "config");
            if (sectionConfig != null) doc.AllUnits.Add(sectionConfig);
            var sc = sectionConfig?.Root as JsonObject;
            var hidden = sc?["visibility"]?.ToString() == "1";
            var pageInfoType = PbiExpr.GetStringLiteral(PbiExpr.GetObjectProperty(sc?["objects"] as JsonObject, "pageInformation", "pageInformationType"));
            var kind = string.Equals(pageInfoType, "Tooltip", StringComparison.OrdinalIgnoreCase) ? PageKind.Tooltip : PageKind.Normal;
            if (kind == PageKind.Normal && (section["filters"]?.ToString() ?? "").Contains("\"howCreated\":1", StringComparison.Ordinal)) kind = PageKind.Drillthrough;
            var page = new PageInfo
            {
                Id = pageId,
                DisplayName = section["displayName"]?.GetValue<string>() ?? pageId,
                Order = order++,
                IsHidden = hidden,
                Kind = kind,
                Width = section["width"]?.GetValue<double>() ?? 1280,
                Height = section["height"]?.GetValue<double>() ?? 720,
                Objects = sc?["objects"] as JsonObject,
                Unit = sectionConfig ?? layoutUnit,
                DisplayNameOwner = section,
            };
            if (section["visualContainers"] is JsonArray containers)
            {
                var i = 0;
                foreach (var vc in containers.OfType<JsonObject>())
                {
                    i++;
                    JsonUnit? cu;
                    try { cu = Embedded(layoutUnit, vc, "config"); }
                    catch (BrandStudioException ex) { doc.Warnings.Add($"Visual {i} de {page.DisplayName} no legible: {ex.Message}"); continue; }
                    if (cu is null) continue;
                    doc.AllUnits.Add(cu);
                    var cfg = (JsonObject)cu.Root;
                    var single = cfg["singleVisual"] as JsonObject;
                    var isGroup = cfg["singleVisualGroup"] is not null;
                    var vType = isGroup ? "group" : single?["visualType"]?.GetValue<string>() ?? "unknown";
                    var isCustom = !isGroup && (doc.PublicCustomVisuals.Contains(vType) || !VisualTypeCatalog.IsBuiltIn(vType));
                    var containerObjects = single?["vcObjects"] as JsonObject;
                    var title = isGroup
                        ? cfg["singleVisualGroup"]?["displayName"]?.GetValue<string>()
                        : PbiExpr.GetStringLiteral(PbiExpr.GetObjectProperty(containerObjects, "title", "text"));
                    var posNode = (cfg["layouts"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault()?["position"] as JsonObject;
                    page.Visuals.Add(new VisualInfo
                    {
                        Id = cfg["name"]?.GetValue<string>() ?? $"{pageId}_{i}",
                        PageId = pageId,
                        VisualType = vType,
                        IsGroup = isGroup,
                        IsHidden = single?["display"]?["mode"]?.GetValue<string>() == "hidden",
                        IsCustomVisual = isCustom,
                        ParentGroup = cfg["parentGroupName"]?.GetValue<string>(),
                        Title = title,
                        Position = PbirAdapter.ReadPosition(posNode),
                        Root = cfg,
                        Objects = single?["objects"] as JsonObject,
                        ContainerObjects = containerObjects,
                        PositionNode = posNode,
                        Unit = cu,
                    });
                }
            }
            doc.Pages.Add(page);
        }
        return doc;
    }

    private static JsonUnit? Embedded(JsonUnit parent, JsonObject owner, string property)
    {
        if (owner[property] is not JsonValue v || !v.TryGetValue<string>(out var text) || string.IsNullOrWhiteSpace(text)) return null;
        var node = JsonText.Parse(text, $"{parent.FilePath}:{property}");
        return new JsonUnit { FilePath = parent.FilePath, Root = node, Parent = parent, Owner = owner, OwnerProperty = property };
    }
}
