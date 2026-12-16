using System.IO.Compression;
using System.Text;

namespace BrandStudio.Tests.Support;

/// <summary>
/// Informe Power BI sintético (formato PBIR) con datos ficticios, empaquetable como PBIX, como proyecto PBIP
/// o como PBIX con el formato heredado (Report/Layout). Contiene casos representativos: colores explícitos,
/// referencias al tema, formato condicional, un KPI con rojo, textos estáticos, imagen compartida entre páginas
/// y una consulta con nombres de medidas que nunca deben modificarse.
/// </summary>
public static class SyntheticReport
{
    public const string Primary = "#005A9C";
    public const string Dark = "#003366";
    public const string Light = "#E6F2FA";
    public const string Red = "#E81123";
    public const string Green = "#1AAB40";
    public const string ClientText = "Empresa ABC";
    /// <summary>Marcadores que solo existen en el modelo/consultas: nunca deben aparecer en informes ni cambiar.</summary>
    public const string ModelMarker = "SECRET_ROW_VALUE_42";
    public const string MeasureName = "Total Empresa ABC #005A9C";
    public const string MashupMarker = "let Source = Sql.Database(\"srv\", \"db\")";
    public const string LogoName = "logo_empresa.png";
    public const string ThemeName = "BrandTheme.json";
    public const int PageCount = 2;
    public const int VisualCount = 9;

    /// <summary>Sustituye los marcadores «n» de una plantilla JSON (evita los límites de llaves de las cadenas interpoladas).</summary>
    private static string F(string template, params object[] args)
    {
        for (var i = 0; i < args.Length; i++) template = template.Replace("«" + i + "»", Convert.ToString(args[i], System.Globalization.CultureInfo.InvariantCulture));
        return template;
    }

    public static string Lit(string hex) => F("""{"solid":{"color":{"expr":{"Literal":{"Value":"'«0»'"}}}}}""", hex);
    public static string TextLit(string text) => F("""{"expr":{"Literal":{"Value":"'«0»'"}}}""", text.Replace("'", "''"));
    private static string Pos(int x, int y, int w, int h) => F("""{"x":«0»,"y":«1»,"z":0,"width":«2»,"height":«3»}""", x, y, w, h);

    private static readonly string Query = F("""
        "query":{"queryState":{"Y":{"projections":[{"field":{"Measure":{"Expression":{"SourceRef":{"Entity":"«0»"}},"Property":"«1»"}},"queryRef":"Ventas.Importe","nativeQueryRef":"SUM(Ventas[Importe])"}]}}}
        """, ClientText, MeasureName);

    public static Dictionary<string, byte[]> LogoPng() => new() { [LogoName] = TestImages.Png(240, 80, (x, y) => x < 20 || x >= 220 ? ((byte)0, (byte)0, (byte)0, (byte)0) : ((byte)0, (byte)90, (byte)156, (byte)255)) };

    /// <summary>Archivos de la carpeta del informe (rutas relativas con '/').</summary>
    public static Dictionary<string, byte[]> ReportFiles()
    {
        var f = new Dictionary<string, string>
        {
            ["definition/version.json"] = """{"$schema":"x","version":"2.0.0"}""",
            ["definition/report.json"] = F("""
                {
                  "themeCollection": {"baseTheme": {"name": "CY24SU10"}, "customTheme": {"name": "«0»"}},
                  "resourcePackages": [{"name": "RegisteredResources", "type": "RegisteredResources", "items": [
                    {"name": "«1»", "path": "«2»", "type": "CustomTheme"},
                    {"name": "«3»", "path": "«4»", "type": "Image"}]}],
                  "objects": {"outspacePane": [{"properties": {"backgroundColor": «5»}}]}
                }
                """, ThemeName, ThemeName, ThemeName, LogoName, LogoName, Lit(Light)),
            ["definition/pages/pages.json"] = """{"pageOrder":["p1","p2"],"activePageName":"p1"}""",
            ["definition/pages/p1/page.json"] = F("""
                {"name":"p1","displayName":"Resumen «0»","width":1280,"height":720,
                 "objects":{"background":[{"properties":{"color":«1»}}]}}
                """, ClientText, Lit("#FFFFFF")),
            ["definition/pages/p1/visuals/v1/visual.json"] = F("""
                {"name":"v1","position":«0»,
                 "visual":{"visualType":"clusteredColumnChart",«1»,
                  "objects":{"dataPoint":[{"properties":{"fill":«2»}},
                                          {"properties":{"fill":«3»},"selector":{"metadata":"Ventas.Importe"}}]},
                  "visualContainerObjects":{"title":[{"properties":{"text":«4»,"fontColor":«5»}}]}}}
                """, Pos(0, 100, 600, 300), Query, Lit(Primary), Lit(Dark), TextLit("Ventas " + ClientText), Lit(Dark)),
            ["definition/pages/p1/visuals/v2/visual.json"] = F("""
                {"name":"v2","position":«0»,
                 "visual":{"visualType":"textbox","objects":{"general":[{"properties":{"paragraphs":[
                   {"textRuns":[{"value":"Informe para «1»","textStyle":{"color":"«2»","fontSize":"14pt"}}]}]}}]}}}
                """, Pos(620, 100, 400, 60), ClientText, Primary),
            ["definition/pages/p1/visuals/v3/visual.json"] = F("""
                {"name":"v3","position":«0»,
                 "visual":{"visualType":"image","objects":{"general":[{"properties":{"imageUrl":{"expr":{"ResourcePackageItem":{"PackageName":"RegisteredResources","PackageType":1,"ItemName":"«1»"}}}}}]}}}
                """, Pos(10, 10, 240, 80), LogoName),
            ["definition/pages/p1/visuals/v4/visual.json"] = F("""
                {"name":"v4","position":«0»,
                 "visual":{"visualType":"clusteredBarChart",«1»,
                  "objects":{"dataPoint":[{"properties":{"fill":{"solid":{"color":{"expr":{"FillRule":{
                     "Input":{"Measure":{"Expression":{"SourceRef":{"Entity":"Ventas"}},"Property":"Importe"}},
                     "FillRule":{"linearGradient2":{"min":{"color":{"Literal":{"Value":"'«2»'"}}},"max":{"color":{"Literal":{"Value":"'«3»'"}}},"nullColoringStrategy":{"strategy":{"Literal":{"Value":"'asZero'"}}}}}}}}}}},
                     "selector":{"data":[{"dataViewWildcard":{"matchingOption":1}}]}}]}}}
                """, Pos(0, 420, 600, 280), Query, Primary, Red),
            ["definition/pages/p1/visuals/v5/visual.json"] = F("""
                {"name":"v5","position":«0»,
                 "visual":{"visualType":"kpi","visualContainerObjects":{"background":[{"properties":{"color":«1»}}]}}}
                """, Pos(620, 420, 300, 200), Lit(Red)),
            ["definition/pages/p1/visuals/v6/visual.json"] = F("""
                {"name":"v6","position":«0»,
                 "visual":{"visualType":"card","visualContainerObjects":{
                   "title":[{"properties":{"text":«1»,"fontColor":«2»}}],
                   "background":[{"properties":{"color":«3»}}]}}}
                """, Pos(940, 420, 300, 200), TextLit("Tarjeta"), Lit("#EEEEEE"), Lit("#FFFFFF")),
            ["definition/pages/p2/page.json"] = """{"name":"p2","displayName":"Detalle","visibility":"HiddenInViewMode","width":1280,"height":720}""",
            ["definition/pages/p2/visuals/w1/visual.json"] = F("""
                {"name":"w1","position":«0»,
                 "visual":{"visualType":"lineChart","objects":{"dataPoint":[{"properties":{"fill":{"solid":{"color":{"expr":{"ThemeDataColor":{"ColorId":2,"Percent":0}}}}}}}]}}}
                """, Pos(0, 100, 600, 300)),
            ["definition/pages/p2/visuals/w2/visual.json"] = F("""
                {"name":"w2","position":«0»,
                 "visual":{"visualType":"pieChart","objects":{"dataPoint":[{"properties":{"fill":«1»}}]}}}
                """, Pos(620, 100, 600, 300), Lit(Primary)),
            ["definition/pages/p2/visuals/w3/visual.json"] = F("""
                {"name":"w3","position":«0»,
                 "visual":{"visualType":"image","objects":{"general":[{"properties":{"imageUrl":{"expr":{"ResourcePackageItem":{"PackageName":"RegisteredResources","PackageType":1,"ItemName":"«1»"}}}}}]}}}
                """, Pos(10, 10, 240, 80), LogoName),
            [$"StaticResources/RegisteredResources/{ThemeName}"] = F("""
                {"name":"Brand","dataColors":["«0»","«1»","«2»"],"good":"«3»","bad":"«4»",
                 "background":"#FFFFFF","foreground":"#252423","customProp":{"keep":true,"nested":{"a":1}},
                 "textClasses":{"label":{"fontSize":10}}}
                """, Primary, Dark, Light, Green, Red),
        };
        var result = f.ToDictionary(k => k.Key, k => Encoding.UTF8.GetBytes(k.Value));
        result[$"StaticResources/RegisteredResources/{LogoName}"] = LogoPng()[LogoName];
        return result;
    }

    /// <summary>Contenido del modelo (binario sintético) con un marcador detectable.</summary>
    public static byte[] DataModelBytes()
    {
        var rnd = new Random(42);
        var data = new byte[8192];
        rnd.NextBytes(data);
        var marker = Encoding.ASCII.GetBytes(ModelMarker);
        marker.CopyTo(data, 1000);
        return data;
    }

    private static Dictionary<string, byte[]> PackageParts() => new()
    {
        ["[Content_Types].xml"] = Encoding.UTF8.GetBytes("""<?xml version="1.0" encoding="utf-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="json" ContentType="" /><Override PartName="/Version" ContentType="" /><Override PartName="/DataModel" ContentType="" /><Override PartName="/SecurityBindings" ContentType="" /></Types>"""),
        ["Version"] = Encoding.Unicode.GetBytes("1.28"),
        ["DataModel"] = DataModelBytes(),
        ["DiagramLayout"] = Encoding.Unicode.GetBytes("""{"version":"1.1.0","diagrams":[]}"""),
        ["Settings"] = Encoding.Unicode.GetBytes("""{"Version":4,"ReportSettings":{},"QueriesSettings":{"Version":"2.140.0.0"}}"""),
        ["Metadata"] = Encoding.Unicode.GetBytes("""{"Version":5,"AutoCreatedRelationships":[],"CreatedFrom":"Cloud","CreatedFromRelease":"2024.10"}"""),
        ["DataMashup"] = Encoding.UTF8.GetBytes(MashupMarker),
        ["SecurityBindings"] = [1, 2, 3, 4, 5, 6, 7, 8],
        ["docProps/custom.xml"] = Encoding.UTF8.GetBytes("""<?xml version="1.0" encoding="utf-8"?><Properties xmlns="http://schemas.openxmlformats.org/officeDocument/2006/custom-properties" xmlns:vt="http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes" />"""),
    };

    /// <summary>Escribe un ZIP con las entradas indicadas (sin compresión para las partes binarias del modelo).</summary>
    public static void WriteZip(string path, IEnumerable<KeyValuePair<string, byte[]>> entries)
    {
        using var fs = new FileStream(path, FileMode.CreateNew);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);
        foreach (var (name, data) in entries)
        {
            var level = name is "DataModel" ? CompressionLevel.NoCompression : CompressionLevel.Optimal;
            var e = zip.CreateEntry(name, level);
            using var s = e.Open();
            s.Write(data);
        }
    }

    /// <summary>PBIX sintético con formato PBIR.</summary>
    public static string WritePbix(string path, Action<Dictionary<string, byte[]>>? customizeReport = null)
    {
        var report = ReportFiles();
        customizeReport?.Invoke(report);
        var entries = PackageParts().ToList();
        entries.InsertRange(1, report.Select(kv => KeyValuePair.Create("Report/" + kv.Key, kv.Value)));
        WriteZip(path, entries);
        return path;
    }

    /// <summary>PBIX sintético con formato heredado (Report/Layout en UTF-16LE con configuraciones incrustadas).</summary>
    public static string WriteLegacyPbix(string path)
    {
        static string Esc(string json) => System.Text.Json.JsonSerializer.Serialize(json, new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        var v1 = F("""{"name":"lv1","layouts":[{"id":0,"position":{"x":0,"y":0,"z":0,"width":400,"height":300}}],"singleVisual":{"visualType":"columnChart","objects":{"dataPoint":[{"properties":{"fill":«0»}}]},"vcObjects":{"title":[{"properties":{"text":«1»}}]}}}""", Lit(Primary), TextLit("Título " + ClientText));
        var v2 = F("""{"name":"lv2","layouts":[{"id":0,"position":{"x":420,"y":0,"z":0,"width":400,"height":300}}],"singleVisual":{"visualType":"barChart","objects":{"dataPoint":[{"properties":{"fill":«0»}}]}}}""", Lit(Dark));
        const string reportConfig = """{"version":"5.59","themeCollection":{"baseTheme":{"name":"CY24SU10"}}}""";
        var layout = F("""
            {"id":0,"resourcePackages":[],"sections":[{"id":0,"name":"ReportSection1","displayName":"Página legado","ordinal":0,"width":1280,"height":720,"displayOption":1,"config":"{}","filters":"[]",
              "visualContainers":[{"x":0,"y":0,"z":0,"width":400,"height":300,"config":«0»,"filters":"[]"},{"x":420,"y":0,"z":0,"width":400,"height":300,"config":«1»,"filters":"[]"}]}],
             "config":«2»,"layoutOptimization":0}
            """, Esc(v1), Esc(v2), Esc(reportConfig));
        var entries = PackageParts().ToList();
        entries.Insert(1, KeyValuePair.Create("Report/Layout", Encoding.Unicode.GetBytes(layout)));
        WriteZip(path, entries);
        return path;
    }

    /// <summary>Proyecto PBIP sintético (informe PBIR + modelo BIM con caché). Devuelve la ruta del .pbip.</summary>
    public static string WritePbip(string root, string name = "Informe")
    {
        Directory.CreateDirectory(root);
        var pbip = Path.Combine(root, name + ".pbip");
        File.WriteAllText(pbip, F("""{"version":"1.0","artifacts":[{"report":{"path":"«0».Report"}}],"settings":{"enableAutoRecovery":true}}""", name));
        var reportDir = Path.Combine(root, name + ".Report");
        foreach (var (rel, data) in ReportFiles())
        {
            var p = Path.Combine(reportDir, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            File.WriteAllBytes(p, data);
        }
        File.WriteAllText(Path.Combine(reportDir, "definition.pbir"), F("""{"version":"4.0","datasetReference":{"byPath":{"path":"../«0».SemanticModel"}}}""", name));
        var sm = Path.Combine(root, name + ".SemanticModel");
        Directory.CreateDirectory(Path.Combine(sm, ".pbi"));
        File.WriteAllText(Path.Combine(sm, "model.bim"), """{"name":"m","compatibilityLevel":1600,"model":{"tables":[{"name":"Ventas","measures":[{"name":"Importe","expression":"SUM(Ventas[Importe])"}]}]}}""");
        File.WriteAllText(Path.Combine(sm, "definition.pbism"), """{"version":"4.0"}""");
        File.WriteAllBytes(Path.Combine(sm, ".pbi", "cache.abf"), DataModelBytes());
        return pbip;
    }
}
