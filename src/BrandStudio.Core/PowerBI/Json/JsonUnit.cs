using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using BrandStudio.Core.Common;

namespace BrandStudio.Core.PowerBI.Json;

/// <summary>
/// Unidad JSON editable: un archivo JSON del informe o un JSON incrustado como cadena dentro de otro
/// (caso del formato PBIR-Legacy, donde la configuración de cada visual es una cadena JSON).
/// </summary>
public sealed class JsonUnit
{
    public required string FilePath { get; init; }
    public required JsonNode Root { get; set; }
    public bool Indented { get; init; }
    public bool Utf16 { get; init; }
    public bool HasBom { get; init; }
    public bool Dirty { get; private set; }

    /// <summary>Para JSON incrustado: unidad contenedora, objeto propietario y propiedad que contiene la cadena.</summary>
    public JsonUnit? Parent { get; init; }
    public JsonObject? Owner { get; init; }
    public string? OwnerProperty { get; init; }

    public string Key => Parent is null ? FilePath : $"{Parent.Key}#{Owner!.GetPath()}.{OwnerProperty}";

    public void MarkDirty() => Dirty = true;

    internal void ClearDirty() => Dirty = false;

    public static JsonUnit Load(ReportFileSet files, string path)
    {
        var bytes = files.Read(path);
        var (text, utf16, bom) = JsonText.Decode(bytes);
        var node = JsonText.Parse(text, path);
        return new JsonUnit { FilePath = path, Root = node, Indented = text.Contains('\n'), Utf16 = utf16, HasBom = bom };
    }
}

public static class JsonText
{
    public static readonly JsonSerializerOptions Compact = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true,
        IndentSize = 2,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static readonly JsonDocumentOptions DocOptions = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Skip,
        MaxDepth = 256,
    };

    public static JsonNode Parse(string text, string context)
    {
        try
        {
            return JsonNode.Parse(text, documentOptions: DocOptions)
                   ?? throw new BrandStudioException(ErrorCode.CorruptFile, $"JSON vacío en {context}.");
        }
        catch (JsonException ex)
        {
            throw new BrandStudioException(ErrorCode.CorruptFile, $"JSON no válido en {context} (línea {ex.LineNumber}).", ex);
        }
    }

    public static (string text, bool utf16, bool bom) Decode(byte[] bytes)
    {
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return (Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2), true, true);
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return (Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3), false, true);
        // UTF-16LE sin BOM (Report/Layout del formato heredado): segundo byte nulo
        if (bytes.Length >= 4 && bytes[1] == 0 && bytes[3] == 0)
            return (Encoding.Unicode.GetString(bytes), true, false);
        return (Encoding.UTF8.GetString(bytes), false, false);
    }

    public static byte[] Encode(string text, bool utf16, bool bom)
    {
        if (utf16)
        {
            var body = Encoding.Unicode.GetBytes(text);
            return bom ? [0xFF, 0xFE, .. body] : body;
        }
        var utf8 = Encoding.UTF8.GetBytes(text);
        return bom ? [0xEF, 0xBB, 0xBF, .. utf8] : utf8;
    }

    public static string Serialize(JsonNode node, bool indented)
    {
        var s = node.ToJsonString(indented ? Indented : Compact);
        return indented ? s.Replace("\r\n", "\n") : s;
    }
}
