using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using BrandStudio.Core.Common;

namespace BrandStudio.Core.PowerBI.Pbix;

/// <summary>Información de paquete relevante para la compatibilidad y la integridad.</summary>
public sealed class PackageInfo
{
    public long FileSize { get; init; }
    public bool HasDataModel { get; init; }
    public long DataModelSize { get; init; }
    public bool HasSecurityBindings { get; init; }
    public string? SensitivityLabel { get; init; }
    public string? CreatedWithVersion { get; init; }
    public string? PackageVersion { get; init; }
    public bool IsThinReport { get; init; }
    public string ConnectionSummary { get; init; } = "";
    public ReportFormat Format { get; init; }
    public bool HasCustomVisuals { get; init; }
}

/// <summary>Partes del PBIX que definen el modelo y sus datos; deben conservarse intactas.</summary>
public static class PbixParts
{
    public const string DataModel = "DataModel";
    public const string SecurityBindings = "SecurityBindings";
    public const string ContentTypes = "[Content_Types].xml";
    public const string ReportPrefix = "Report/";

    /// <summary>Partes protegidas comparadas por hash entre origen y resultado.</summary>
    public static readonly string[] Protected = ["DataModel", "DiagramLayout", "Connections", "Settings", "Metadata", "Version", "DataMashup", "docProps/custom.xml"];
}

public static class PbixInspector
{
    public static PackageInfo Inspect(ZipPackage pkg)
    {
        string? label = null, created = null, version = null, conn = "";
        if (pkg.Contains("docProps/custom.xml"))
        {
            var xml = Encoding.UTF8.GetString(pkg.ReadAllBytes("docProps/custom.xml", 1 << 20));
            var m = Regex.Match(xml, "MSIP_Label_[0-9a-fA-F-]+_Name\"><vt:lpwstr>([^<]*)</vt:lpwstr>");
            if (m.Success) label = System.Net.WebUtility.HtmlDecode(m.Groups[1].Value);
        }
        if (pkg.Contains("Settings"))
        {
            try
            {
                var (text, _, _) = Json.JsonText.Decode(pkg.ReadAllBytes("Settings", 1 << 20));
                created = JsonNode.Parse(text)?["QueriesSettings"]?["Version"]?.GetValue<string>();
            }
            catch { /* metadatos no críticos */ }
        }
        if (pkg.Contains("Version"))
        {
            var (text, _, _) = Json.JsonText.Decode(pkg.ReadAllBytes("Version", 4096));
            version = text.Trim('\0', ' ', '\r', '\n');
        }
        var hasModel = pkg.Contains(PbixParts.DataModel);
        if (pkg.Contains("Connections"))
        {
            try
            {
                var (text, _, _) = Json.JsonText.Decode(pkg.ReadAllBytes("Connections", 1 << 20));
                var node = JsonNode.Parse(text);
                if (node?["Connections"] is JsonArray arr && arr.Count > 0)
                    conn = "Conexión en directo a un modelo semántico remoto";
            }
            catch { /* no crítico */ }
        }
        var format = pkg.Contains("Report/definition/report.json") ? ReportFormat.Pbir
            : pkg.Contains("Report/Layout") ? ReportFormat.PbirLegacy : ReportFormat.Unknown;
        return new PackageInfo
        {
            FileSize = new FileInfo(pkg.FilePath).Length,
            HasDataModel = hasModel,
            DataModelSize = pkg.Find(PbixParts.DataModel)?.UncompressedSize ?? 0,
            HasSecurityBindings = pkg.Contains(PbixParts.SecurityBindings),
            SensitivityLabel = label,
            CreatedWithVersion = created,
            PackageVersion = version,
            IsThinReport = !hasModel,
            ConnectionSummary = !hasModel ? (conn.Length > 0 ? conn : "Informe sin modelo local (conexión en directo)") : "Modelo local (importación, DirectQuery o compuesto)",
            Format = format,
            HasCustomVisuals = pkg.Entries.Any(e => e.Name.StartsWith("Report/CustomVisuals/", StringComparison.Ordinal)),
        };
    }

    /// <summary>Calcula los hashes de las partes protegidas (modelo, conexiones, consultas...).</summary>
    public static Dictionary<string, string> HashProtectedParts(ZipPackage pkg, CancellationToken ct = default)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var part in PbixParts.Protected)
        {
            ct.ThrowIfCancellationRequested();
            if (pkg.Contains(part)) result[part] = pkg.HashEntry(part);
        }
        return result;
    }
}
