using BrandStudio.Core.Themes;
using BrandStudio.Infrastructure;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BrandStudio.App.ViewModels;

public enum ThemeSection { Visual, Json, Validation, Compare }

/// <summary>Color de nivel superior del tema (foreground, background, good…). Vacío = no definido (se hereda del tema base).</summary>
public sealed partial class ThemeColorKeyItem : ObservableObject
{
    public ThemeColorKeyItem(string key, string label, string group, string? hex)
    {
        Key = key; Label = label; Group = group;
        _isSet = hex != null;
        _hex = hex ?? "#FFFFFF";
    }

    public string Key { get; }
    public string Label { get; }
    public string Group { get; }
    public bool IsSemantic => ThemeDocument.SemanticKeys.Contains(Key);
    [ObservableProperty] private string _hex;
    [ObservableProperty] private bool _isSet;

    public event Action? Changed;
    partial void OnHexChanged(string value) { IsSet = true; Changed?.Invoke(); }
    partial void OnIsSetChanged(bool value) => Changed?.Invoke();

    public static string LabelFor(string key) => key switch
    {
        "foreground" => "Texto principal",
        "foregroundNeutralSecondary" => "Texto secundario",
        "foregroundNeutralTertiary" => "Texto terciario",
        "background" => "Fondo",
        "backgroundLight" => "Fondo claro",
        "backgroundNeutral" => "Fondo neutro",
        "secondaryBackground" => "Fondo secundario",
        "tableAccent" => "Acento de tablas",
        "good" => "Positivo (good)",
        "neutral" => "Neutro (neutral)",
        "bad" => "Negativo (bad)",
        "maximum" => "Máximo",
        "center" => "Centro",
        "minimum" => "Mínimo",
        "null" => "Sin valor (null)",
        "hyperlink" => "Hipervínculo",
        "visitedHyperlink" => "Hipervínculo visitado",
        "firstLevelElements" => "Elementos de 1.er nivel",
        "secondLevelElements" => "Elementos de 2.º nivel",
        "thirdLevelElements" => "Elementos de 3.er nivel",
        "fourthLevelElements" => "Elementos de 4.º nivel",
        _ => key,
    };

    public static string GroupFor(string key) => key switch
    {
        "good" or "neutral" or "bad" => "Estados (semánticos)",
        "maximum" or "center" or "minimum" or "null" => "Escalas divergentes",
        "hyperlink" or "visitedHyperlink" or "tableAccent" => "Acentos",
        "background" or "backgroundLight" or "backgroundNeutral" or "secondaryBackground" => "Fondos",
        _ => "Texto y estructura",
    };
}

public sealed record ThemeColorGroup(string Name, IReadOnlyList<ThemeColorKeyItem> Items);

public sealed class ThemeListItem(StoredTheme theme, IReadOnlyList<string> colors)
{
    public StoredTheme Theme { get; } = theme;
    public string Name => Theme.Name;
    public string FilePath => Theme.FilePath;
    public string Detail => $"{Theme.ColorCount} colores · {Theme.Modified:dd/MM/yyyy HH:mm}";
    public IReadOnlyList<string> Colors { get; } = colors;
    public override string ToString() => Name;
}

public sealed class IssueItem(ThemeIssue issue)
{
    public ThemeIssue Issue { get; } = issue;
    public string Severity => Issue.Severity;
    public string Path => string.IsNullOrEmpty(Issue.Path) ? "(raíz)" : Issue.Path;
    public string Message => Issue.Message;
    /// <summary>Clave de estado para los convertidores StatusBrush del sistema de diseño.</summary>
    public string Status => Issue.Severity switch { "Error" => "err", "Advertencia" => "warn", _ => "info" };
    public string Icon => Issue.Severity switch { "Error" => "", "Advertencia" => "", _ => "" };
}

public sealed class DiffItem(ThemeDifference d)
{
    public string Path => string.IsNullOrEmpty(d.Path) ? "(raíz)" : d.Path;
    public string Left => Show(d.Left);
    public string Right => Show(d.Right);
    /// <summary>Muestra los valores JSON sin secuencias de escape Unicode (\u00ED → í).</summary>
    private static string Show(string? json)
    {
        if (json is null) return "—";
        try { return System.Text.Json.Nodes.JsonNode.Parse(json)?.ToJsonString(new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) ?? json; }
        catch (System.Text.Json.JsonException) { return json; }
    }
    public string Kind => d.Left is null ? "Solo en B" : d.Right is null ? "Solo en A" : "Distinto";
    public string? LeftColor => Color(d.Left);
    public string? RightColor => Color(d.Right);
    private static string? Color(string? json)
    {
        var s = json?.Trim('"');
        return BrandStudio.Core.ColorEngine.ColorValue.IsHexColor(s) ? s : null;
    }
}
