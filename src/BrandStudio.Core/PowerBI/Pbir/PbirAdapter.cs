using System.Text.Json.Nodes;
using BrandStudio.Core.Common;
using BrandStudio.Core.PowerBI.Json;

namespace BrandStudio.Core.PowerBI.Pbir;

/// <summary>Adaptador del formato PBIR (definition/ con un JSON por página y visual).</summary>
public static class PbirAdapter
{
    public const string ReportJson = "definition/report.json";

    public static bool CanRead(ReportFileSet files) => files.Exists(ReportJson);

    public static ReportDocument Read(ReportFileSet files, string name, SourceKind source)
    {
        var reportUnit = JsonUnit.Load(files, ReportJson);
        var report = reportUnit.Root as JsonObject ?? throw new BrandStudioException(ErrorCode.CorruptFile, "report.json no es un objeto.");
        string? version = null;
        if (files.Exists("definition/version.json"))
        {
            var v = JsonUnit.Load(files, "definition/version.json");
            version = v.Root["version"]?.GetValue<string>();
        }
        var doc = new ReportDocument
        {
            Name = name, Format = ReportFormat.Pbir, Source = source, FormatVersion = version, Files = files,
            ReportUnit = reportUnit, ReportObjects = report["objects"] as JsonObject,
        };
        doc.AllUnits.Add(reportUnit);

        if (report["publicCustomVisuals"] is JsonArray pcv)
            doc.PublicCustomVisuals.AddRange(pcv.Select(x => x?.GetValue<string>() ?? "").Where(x => x.Length > 0));

        // Recursos
        if (report["resourcePackages"] is JsonArray packages)
        {
            foreach (var pkg in packages.OfType<JsonObject>())
            {
                var pkgName = pkg["name"]?.GetValue<string>() ?? "";
                if (pkg["items"] is not JsonArray items) continue;
                foreach (var it in items.OfType<JsonObject>())
                {
                    var itemName = it["name"]?.GetValue<string>() ?? "";
                    var path = it["path"]?.GetValue<string>() ?? itemName;
                    var rel = $"StaticResources/{pkgName}/{path}";
                    if (!PathSafety.IsSafeRelativePath(rel))
                    {
                        doc.Warnings.Add($"Recurso con ruta no permitida ignorado: {itemName}");
                        continue;
                    }
                    doc.Resources.Add(new ResourceItem
                    {
                        Name = itemName, FilePath = rel, Type = it["type"]?.ToString() ?? "", PackageName = pkgName,
                    });
                }
            }
        }

        // Tema
        var tc = report["themeCollection"] as JsonObject;
        string? baseName = tc?["baseTheme"]?["name"]?.GetValue<string>();
        string? customName = tc?["customTheme"]?["name"]?.GetValue<string>();
        doc.Theme = new ThemeReference
        {
            BaseThemeName = baseName,
            CustomThemeName = customName,
            CustomThemePath = customName is null ? null : doc.Resources.FirstOrDefault(r => r.Name == customName && r.PackageName != "SharedResources")?.FilePath,
            BaseThemePath = baseName is null ? null : doc.Resources.FirstOrDefault(r => r.Name == baseName)?.FilePath,
        };

        // Páginas en orden
        var order = new List<string>();
        if (files.Exists("definition/pages/pages.json"))
        {
            var pagesUnit = JsonUnit.Load(files, "definition/pages/pages.json");
            doc.AllUnits.Add(pagesUnit);
            if (pagesUnit.Root["pageOrder"] is JsonArray po)
                order.AddRange(po.Select(x => x?.GetValue<string>() ?? "").Where(x => x.Length > 0));
        }
        var pageFolders = files.Paths
            .Where(p => p.StartsWith("definition/pages/", StringComparison.Ordinal) && p.EndsWith("/page.json", StringComparison.Ordinal))
            .Select(p => p["definition/pages/".Length..^"/page.json".Length])
            .Where(p => !p.Contains('/'))
            .ToList();
        foreach (var extra in pageFolders.Where(p => !order.Contains(p))) order.Add(extra);
        var mobileVisuals = files.Paths.Where(p => p.EndsWith("/mobile.json", StringComparison.Ordinal)).ToHashSet();

        var idx = 0;
        foreach (var pageId in order)
        {
            var pagePath = $"definition/pages/{pageId}/page.json";
            if (!files.Exists(pagePath))
            {
                doc.Warnings.Add($"La página {pageId} está en pages.json pero no tiene definición.");
                continue;
            }
            var pu = JsonUnit.Load(files, pagePath);
            doc.AllUnits.Add(pu);
            var po = (JsonObject)pu.Root;
            var kind = PageKind.Normal;
            var pbType = po["pageBinding"]?["type"]?.GetValue<string>();
            var type = po["type"]?.GetValue<string>();
            if (string.Equals(pbType, "Drillthrough", StringComparison.OrdinalIgnoreCase)) kind = PageKind.Drillthrough;
            if (string.Equals(pbType, "Tooltip", StringComparison.OrdinalIgnoreCase) || string.Equals(type, "Tooltip", StringComparison.OrdinalIgnoreCase)) kind = PageKind.Tooltip;
            var page = new PageInfo
            {
                Id = pageId,
                DisplayName = po["displayName"]?.GetValue<string>() ?? pageId,
                Order = idx++,
                IsHidden = string.Equals(po["visibility"]?.GetValue<string>(), "HiddenInViewMode", StringComparison.OrdinalIgnoreCase),
                Kind = kind,
                Width = po["width"]?.GetValue<double>() ?? 1280,
                Height = po["height"]?.GetValue<double>() ?? 720,
                Objects = po["objects"] as JsonObject,
                Unit = pu,
                DisplayNameOwner = po,
            };
            var prefix = $"definition/pages/{pageId}/visuals/";
            var visualPaths = files.Paths.Where(p => p.StartsWith(prefix, StringComparison.Ordinal) && p.EndsWith("/visual.json", StringComparison.Ordinal)).OrderBy(p => p, StringComparer.Ordinal);
            foreach (var vp in visualPaths)
            {
                JsonUnit vu;
                try { vu = JsonUnit.Load(files, vp); }
                catch (BrandStudioException ex)
                {
                    doc.Warnings.Add($"Visual no legible en {page.DisplayName}: {ex.Message}");
                    continue;
                }
                doc.AllUnits.Add(vu);
                var vo = (JsonObject)vu.Root;
                var visual = vo["visual"] as JsonObject;
                var isGroup = vo["visualGroup"] is not null;
                var vType = isGroup ? "group" : visual?["visualType"]?.GetValue<string>() ?? "unknown";
                var isCustom = !isGroup && (doc.PublicCustomVisuals.Contains(vType) || !VisualTypeCatalog.IsBuiltIn(vType));
                var pos = vo["position"] as JsonObject;
                var containerObjects = visual?["visualContainerObjects"] as JsonObject;
                var title = PbiExpr.GetStringLiteral(PbiExpr.GetObjectProperty(containerObjects, "title", "text"));
                if (isGroup) title = vo["visualGroup"]?["displayName"]?.GetValue<string>() ?? title;
                var vId = vo["name"]?.GetValue<string>() ?? vp.Split('/')[^2];
                page.Visuals.Add(new VisualInfo
                {
                    Id = vId,
                    PageId = pageId,
                    VisualType = vType,
                    IsGroup = isGroup,
                    IsHidden = vo["isHidden"]?.GetValue<bool>() ?? false,
                    IsCustomVisual = isCustom,
                    ParentGroup = vo["parentGroupName"]?.GetValue<string>(),
                    Title = title,
                    Position = ReadPosition(pos),
                    Root = vo,
                    Objects = visual?["objects"] as JsonObject,
                    ContainerObjects = containerObjects,
                    PositionNode = pos,
                    Unit = vu,
                });
                if (mobileVisuals.Contains(vp.Replace("/visual.json", "/mobile.json"))) page.HasMobileLayout = true;
            }
            doc.Pages.Add(page);
        }

        doc.BookmarkCount = files.Paths.Count(p => p.StartsWith("definition/bookmarks/", StringComparison.Ordinal) && p.EndsWith(".bookmark.json", StringComparison.Ordinal));
        return doc;
    }

    internal static PagePosition ReadPosition(JsonObject? pos)
    {
        if (pos is null) return new PagePosition();
        static double D(JsonNode? n) => n is JsonValue v && v.TryGetValue<double>(out var d) ? d : 0;
        return new PagePosition { X = D(pos["x"]), Y = D(pos["y"]), Z = D(pos["z"]), Width = D(pos["width"]), Height = D(pos["height"]) };
    }
}
