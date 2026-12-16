using BrandStudio.Core.PowerBI;

namespace BrandStudio.Core.Domain;

public enum ElementScope { Report, Page, Visual, Theme, Resource }

/// <summary>Ubicación de un elemento detectado dentro del informe.</summary>
public sealed record ElementLocation
{
    public ElementScope Scope { get; init; }
    public string? PageId { get; init; }
    public string? PageName { get; init; }
    public string? VisualId { get; init; }
    public string? VisualType { get; init; }
    public string? VisualLabel { get; init; }
    public bool PageHidden { get; init; }

    public VisualCategory Category => VisualType is null ? VisualCategory.Other : VisualTypeCatalog.GetCategory(VisualType, IsCustomVisual);
    public bool IsCustomVisual { get; init; }

    public string Describe() => Scope switch
    {
        ElementScope.Report => "Informe",
        ElementScope.Theme => "Tema del informe",
        ElementScope.Resource => "Recursos",
        ElementScope.Page => $"Página «{PageName}»",
        _ => $"{PageName} › {VisualLabel}",
    };

    public static ElementLocation ForVisual(PageInfo page, VisualInfo v) => new()
    {
        Scope = ElementScope.Visual, PageId = page.Id, PageName = page.DisplayName, VisualId = v.Id, VisualType = v.VisualType,
        VisualLabel = v.DisplayLabel, PageHidden = page.IsHidden, IsCustomVisual = v.IsCustomVisual,
    };

    public static ElementLocation ForPage(PageInfo page) => new()
    {
        Scope = ElementScope.Page, PageId = page.Id, PageName = page.DisplayName, PageHidden = page.IsHidden,
    };
}
