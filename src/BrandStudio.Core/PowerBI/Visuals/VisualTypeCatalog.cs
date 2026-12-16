namespace BrandStudio.Core.PowerBI;

/// <summary>Categorías de elementos personalizables (sección 10 de la especificación).</summary>
public enum VisualCategory
{
    BarChart, ColumnChart, PieChart, LineChart, AreaChart, ComboChart, Table, Matrix, Card, Kpi, Gauge, Slicer,
    Button, Shape, TextBox, Image, Map, Scatter, Funnel, Treemap, Waterfall, Ribbon, Group, CustomVisual, Other,
}

/// <summary>Partes de formato que se pueden incluir o excluir de forma independiente.</summary>
public enum FormatPart
{
    DataColors, Titles, Subtitles, DataLabels, Axes, Legends, Borders, Shadows, VisualBackground,
    PageBackground, CanvasBackground, Headers, Icons, Text, Dividers, FilterPane, Other,
}

public static class VisualTypeCatalog
{
    private static readonly Dictionary<string, (VisualCategory Category, string Name)> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["barChart"] = (VisualCategory.BarChart, "Gráfico de barras agrupadas"),
        ["clusteredBarChart"] = (VisualCategory.BarChart, "Gráfico de barras agrupadas"),
        ["hundredPercentStackedBarChart"] = (VisualCategory.BarChart, "Barras 100 % apiladas"),
        ["stackedBarChart"] = (VisualCategory.BarChart, "Barras apiladas"),
        ["columnChart"] = (VisualCategory.ColumnChart, "Gráfico de columnas"),
        ["clusteredColumnChart"] = (VisualCategory.ColumnChart, "Columnas agrupadas"),
        ["hundredPercentStackedColumnChart"] = (VisualCategory.ColumnChart, "Columnas 100 % apiladas"),
        ["stackedColumnChart"] = (VisualCategory.ColumnChart, "Columnas apiladas"),
        ["pieChart"] = (VisualCategory.PieChart, "Gráfico circular"),
        ["donutChart"] = (VisualCategory.PieChart, "Gráfico de anillos"),
        ["lineChart"] = (VisualCategory.LineChart, "Gráfico de líneas"),
        ["areaChart"] = (VisualCategory.AreaChart, "Gráfico de áreas"),
        ["stackedAreaChart"] = (VisualCategory.AreaChart, "Áreas apiladas"),
        ["hundredPercentStackedAreaChart"] = (VisualCategory.AreaChart, "Áreas 100 % apiladas"),
        ["lineClusteredColumnComboChart"] = (VisualCategory.ComboChart, "Líneas y columnas agrupadas"),
        ["lineStackedColumnComboChart"] = (VisualCategory.ComboChart, "Líneas y columnas apiladas"),
        ["tableEx"] = (VisualCategory.Table, "Tabla"),
        ["table"] = (VisualCategory.Table, "Tabla"),
        ["pivotTable"] = (VisualCategory.Matrix, "Matriz"),
        ["matrix"] = (VisualCategory.Matrix, "Matriz"),
        ["card"] = (VisualCategory.Card, "Tarjeta"),
        ["cardVisual"] = (VisualCategory.Card, "Tarjeta (nueva)"),
        ["multiRowCard"] = (VisualCategory.Card, "Tarjeta de varias filas"),
        ["kpi"] = (VisualCategory.Kpi, "KPI"),
        ["gauge"] = (VisualCategory.Gauge, "Medidor"),
        ["slicer"] = (VisualCategory.Slicer, "Segmentador"),
        ["advancedSlicerVisual"] = (VisualCategory.Slicer, "Segmentador de botones"),
        ["listSlicer"] = (VisualCategory.Slicer, "Segmentador de lista"),
        ["textSlicer"] = (VisualCategory.Slicer, "Segmentador de texto"),
        ["actionButton"] = (VisualCategory.Button, "Botón"),
        ["bookmarkNavigator"] = (VisualCategory.Button, "Navegador de marcadores"),
        ["pageNavigator"] = (VisualCategory.Button, "Navegador de páginas"),
        ["shape"] = (VisualCategory.Shape, "Forma"),
        ["basicShape"] = (VisualCategory.Shape, "Forma"),
        ["textbox"] = (VisualCategory.TextBox, "Cuadro de texto"),
        ["image"] = (VisualCategory.Image, "Imagen"),
        ["map"] = (VisualCategory.Map, "Mapa"),
        ["filledMap"] = (VisualCategory.Map, "Mapa coroplético"),
        ["shapeMap"] = (VisualCategory.Map, "Mapa de formas"),
        ["azureMap"] = (VisualCategory.Map, "Azure Maps"),
        ["scatterChart"] = (VisualCategory.Scatter, "Dispersión"),
        ["funnel"] = (VisualCategory.Funnel, "Embudo"),
        ["treemap"] = (VisualCategory.Treemap, "Gráfico de rectángulos"),
        ["waterfallChart"] = (VisualCategory.Waterfall, "Cascada"),
        ["ribbonChart"] = (VisualCategory.Ribbon, "Gráfico de cintas"),
        ["decompositionTreeVisual"] = (VisualCategory.Other, "Árbol de descomposición"),
        ["keyDriversVisual"] = (VisualCategory.Other, "Influenciadores clave"),
        ["qnaVisual"] = (VisualCategory.Other, "Preguntas y respuestas"),
        ["group"] = (VisualCategory.Group, "Grupo"),
    };

    public static bool IsBuiltIn(string visualType) => Known.ContainsKey(visualType);

    public static VisualCategory GetCategory(string visualType, bool isCustom = false)
    {
        if (Known.TryGetValue(visualType, out var k)) return k.Category;
        return isCustom ? VisualCategory.CustomVisual : VisualCategory.Other;
    }

    public static string GetDisplayName(string visualType) =>
        Known.TryGetValue(visualType, out var k) ? k.Name : visualType;

    public static string GetCategoryName(VisualCategory c) => c switch
    {
        VisualCategory.BarChart => "Gráficos de barras",
        VisualCategory.ColumnChart => "Gráficos de columnas",
        VisualCategory.PieChart => "Gráficos circulares",
        VisualCategory.LineChart => "Gráficos de líneas",
        VisualCategory.AreaChart => "Gráficos de áreas",
        VisualCategory.ComboChart => "Gráficos combinados",
        VisualCategory.Table => "Tablas",
        VisualCategory.Matrix => "Matrices",
        VisualCategory.Card => "Tarjetas",
        VisualCategory.Kpi => "KPI",
        VisualCategory.Gauge => "Medidores",
        VisualCategory.Slicer => "Segmentadores",
        VisualCategory.Button => "Botones",
        VisualCategory.Shape => "Formas",
        VisualCategory.TextBox => "Cuadros de texto",
        VisualCategory.Image => "Imágenes",
        VisualCategory.Map => "Mapas",
        VisualCategory.Scatter => "Dispersión",
        VisualCategory.Funnel => "Embudos",
        VisualCategory.Treemap => "Rectángulos",
        VisualCategory.Waterfall => "Cascada",
        VisualCategory.Ribbon => "Cintas",
        VisualCategory.Group => "Grupos",
        VisualCategory.CustomVisual => "Visuales personalizados",
        _ => "Otros",
    };

    public static string GetFormatPartName(FormatPart p) => p switch
    {
        FormatPart.DataColors => "Colores de datos y series",
        FormatPart.Titles => "Títulos",
        FormatPart.Subtitles => "Subtítulos",
        FormatPart.DataLabels => "Etiquetas de datos",
        FormatPart.Axes => "Ejes",
        FormatPart.Legends => "Leyendas",
        FormatPart.Borders => "Bordes",
        FormatPart.Shadows => "Sombras",
        FormatPart.VisualBackground => "Fondos de visuales",
        FormatPart.PageBackground => "Fondos de página",
        FormatPart.CanvasBackground => "Fondos del lienzo",
        FormatPart.Headers => "Encabezados",
        FormatPart.Icons => "Iconos",
        FormatPart.Text => "Textos",
        FormatPart.Dividers => "Líneas divisorias",
        FormatPart.FilterPane => "Panel de filtros",
        _ => "Otras propiedades",
    };

    /// <summary>Clasifica un objeto de formato (nombre del objeto en objects / visualContainerObjects) en una parte de formato.</summary>
    public static FormatPart ClassifyObject(string objectName, string propertyName, bool containerLevel)
    {
        var o = objectName.ToLowerInvariant();
        var p = propertyName.ToLowerInvariant();
        if (containerLevel)
        {
            return o switch
            {
                "title" => FormatPart.Titles,
                "subtitle" => FormatPart.Subtitles,
                "background" => FormatPart.VisualBackground,
                "border" => FormatPart.Borders,
                "dropshadow" => FormatPart.Shadows,
                "visualheader" or "visualheadertooltip" => FormatPart.Headers,
                "divider" => FormatPart.Dividers,
                "visualtooltip" => FormatPart.Other,
                _ => FormatPart.Other,
            };
        }
        return o switch
        {
            "datapoint" or "datacolors" or "columnformatting" or "series" or "fillpoint" => FormatPart.DataColors,
            "labels" or "datalabels" or "categorylabels" or "calloutvalue" or "detaillabels" or "values" => FormatPart.DataLabels,
            "categoryaxis" or "valueaxis" or "y1axis" or "y2axis" or "xaxis" or "yaxis" or "gridlines" => FormatPart.Axes,
            "legend" => FormatPart.Legends,
            "title" => FormatPart.Titles,
            "subtitle" => FormatPart.Subtitles,
            "background" or "fill" when p is "color" or "fillcolor" => FormatPart.VisualBackground,
            "outspace" or "wallpaper" => FormatPart.CanvasBackground,
            "icon" or "shape" or "image" => FormatPart.Icons,
            "line" or "outline" or "border" => FormatPart.Borders,
            "text" or "general" or "columnheaders" or "rowheaders" or "values" or "grid" or "total" or "subtotals" or "header" or "items" => FormatPart.Text,
            "divider" => FormatPart.Dividers,
            "outspacepane" or "filtercard" => FormatPart.FilterPane,
            _ => FormatPart.Other,
        };
    }
}
