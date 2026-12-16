using System.Text.Json.Nodes;
using BrandStudio.Core.Common;
using BrandStudio.Core.Domain;
using BrandStudio.Core.PowerBI;
using BrandStudio.Core.PowerBI.Json;

namespace BrandStudio.Core.ImageEngine;

public enum ImageUsage { ImageVisual, PageBackground, CanvasBackground, VisualBackground, ButtonIcon, ShapeFill, Other }

/// <summary>Referencia de un visual, página o informe a un recurso de imagen.</summary>
public sealed class ImageReference
{
    public required ElementLocation Location { get; init; }
    public required JsonUnit Unit { get; init; }
    /// <summary>Objeto ResourcePackageItem que contiene ItemName.</summary>
    public required JsonObject ItemNode { get; init; }
    public ImageUsage Usage { get; init; }
    public VisualInfo? Visual { get; init; }
    public PageInfo? Page { get; init; }
    public string JsonPath => ItemNode.GetPath();
}

/// <summary>Recurso gráfico del informe con sus metadatos, referencias y puntuación de logotipo.</summary>
public sealed class ImageAsset
{
    public required ResourceItem Resource { get; init; }
    public required byte[] Data { get; init; }
    public ImageMetadata? Metadata { get; init; }
    public string? Error { get; init; }
    public string Sha256 { get; init; } = "";
    public ulong? PHash { get; init; }
    public List<ImageReference> References { get; } = [];
    public double LogoConfidence { get; set; }
    public List<string> LogoReasons { get; } = [];
    public IReadOnlyList<string> PageNames => References.Select(r => r.Location.PageName).Where(n => n != null).Distinct().ToList()!;
    public string Name => Resource.Name;
    public int ReferenceCount => References.Count;
    public string ConfidenceLabel => LogoConfidence switch { >= 0.7 => "Alta", >= 0.45 => "Media", >= 0.25 => "Baja", _ => "Muy baja" };
}

public static class ImageAnalyzer
{
    /// <summary>Inventaría las imágenes registradas, sus referencias y su probabilidad de ser logotipos.</summary>
    public static List<ImageAsset> Analyze(ReportDocument doc)
    {
        var assets = new List<ImageAsset>();
        foreach (var res in doc.Resources.Where(r => r.IsImage || IsImageName(r.Name)))
        {
            if (!doc.Files.Exists(res.FilePath)) { doc.Warnings.Add($"Recurso de imagen inexistente: {res.Name}"); continue; }
            var data = doc.Files.Read(res.FilePath);
            ImageMetadata? meta = null; string? error = null;
            try { meta = ImageInspector.Inspect(data); }
            catch (BrandStudioException ex) { error = ex.Message; }
            assets.Add(new ImageAsset
            {
                Resource = res, Data = data, Metadata = meta, Error = error, Sha256 = Hashing.Sha256(data), PHash = PerceptualHash.Compute(data),
            });
        }
        var byName = assets.ToDictionary(a => a.Resource.Name, StringComparer.Ordinal);
        foreach (var page in doc.Pages)
        {
            if (page.Objects != null)
                foreach (var (node, path) in FindItems(page.Objects))
                    Attach(byName, node, new ImageReference
                    {
                        Location = ElementLocation.ForPage(page), Unit = page.Unit, ItemNode = node, Page = page,
                        Usage = path.Contains("outspace", StringComparison.OrdinalIgnoreCase) || path.Contains("wallpaper", StringComparison.OrdinalIgnoreCase) ? ImageUsage.CanvasBackground : ImageUsage.PageBackground,
                    });
            foreach (var v in page.Visuals)
            {
                foreach (var src in new[] { v.Objects, v.ContainerObjects })
                {
                    if (src is null) continue;
                    foreach (var (node, path) in FindItems(src))
                    {
                        var usage = v.VisualType == "image" ? ImageUsage.ImageVisual
                            : src == v.ContainerObjects && path.Contains("background", StringComparison.OrdinalIgnoreCase) ? ImageUsage.VisualBackground
                            : v.VisualType is "actionButton" or "pageNavigator" or "bookmarkNavigator" ? ImageUsage.ButtonIcon
                            : v.VisualType is "shape" or "basicShape" ? ImageUsage.ShapeFill : ImageUsage.Other;
                        Attach(byName, node, new ImageReference { Location = ElementLocation.ForVisual(page, v), Unit = v.Unit, ItemNode = node, Visual = v, Page = page, Usage = usage });
                    }
                }
            }
        }
        foreach (var a in assets) ScoreLogo(a, doc);
        return assets.OrderByDescending(a => a.LogoConfidence).ThenByDescending(a => a.ReferenceCount).ToList();
    }

    private static bool IsImageName(string n) =>
        n.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)
        || n.EndsWith(".svg", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".gif", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase);

    private static void Attach(Dictionary<string, ImageAsset> byName, JsonObject node, ImageReference reference)
    {
        var item = node["ItemName"]?.GetValue<string>();
        if (item != null && byName.TryGetValue(item, out var asset)) asset.References.Add(reference);
    }

    internal static IEnumerable<(JsonObject Node, string Path)> FindItems(JsonNode root)
    {
        var stack = new Stack<JsonNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            if (n is JsonObject o)
            {
                if (o["ResourcePackageItem"] is JsonObject rpi) { yield return (rpi, rpi.GetPath()); continue; }
                foreach (var (_, c) in o) if (c != null) stack.Push(c);
            }
            else if (n is JsonArray a) foreach (var c in a) if (c != null) stack.Push(c);
        }
    }

    private static void ScoreLogo(ImageAsset a, ReportDocument doc)
    {
        double score = 0;
        var name = SemanticNormalize(a.Resource.Name);
        if (name.Contains("logo") || name.Contains("marca") || name.Contains("brand") || name.Contains("empresa") || name.Contains("corporat") || name.Contains("company"))
        { score += 0.4; a.LogoReasons.Add("El nombre del recurso sugiere un logotipo"); }
        if (a.Metadata is { } m)
        {
            if (m.AspectRatio is >= 1.4 and <= 6) { score += 0.12; a.LogoReasons.Add($"Relación de aspecto horizontal ({m.AspectRatio:0.0}:1)"); }
            else if (m.AspectRatio is >= 0.8 and < 1.4) { score += 0.05; }
            if (m.HasTransparency) { score += 0.1; a.LogoReasons.Add("Fondo transparente"); }
            if (m.Format is ImageFormat.Png or ImageFormat.Svg) score += 0.03;
            if (m.Width * m.Height > 4_000_000) { score -= 0.2; a.LogoReasons.Add("Dimensiones propias de una imagen de fondo"); }
        }
        var pages = a.PageNames.Count;
        if (pages >= 2) { score += Math.Min(0.25, 0.08 * pages); a.LogoReasons.Add($"Se repite en {pages} páginas"); }
        var top = a.References.Count(r => r.Visual != null && r.Page != null && r.Visual.Position.Y + r.Visual.Position.Height <= r.Page.Height * 0.2);
        if (top > 0) { score += 0.15; a.LogoReasons.Add("Ubicado en la zona de encabezado"); }
        if (a.References.Any(r => r.Usage is ImageUsage.PageBackground or ImageUsage.CanvasBackground)) { score -= 0.25; a.LogoReasons.Add("Usado como fondo"); }
        if (a.References.Any(r => r.Usage == ImageUsage.ButtonIcon)) { score -= 0.15; a.LogoReasons.Add("Usado como icono de botón"); }
        if (a.References.Count == 0) { score -= 0.1; a.LogoReasons.Add("No está referenciado por ningún visual"); }
        a.LogoConfidence = Math.Clamp(score, 0, 1);
    }

    private static string SemanticNormalize(string s) => ColorEngine.SemanticClassifier.Normalize(s);
}
