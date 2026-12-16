using BrandStudio.Core.Domain;
using BrandStudio.Core.PowerBI.Json;

namespace BrandStudio.Core.Processing;

public enum OperationKind { Color, ThemeColor, ThemeFreeze, Image, ImageResourceCopy, Position, Text, PageName, ThemeOverlay, VisualLock }

public enum OperationStatus { Apply, Protected, Excluded, Unsupported, Warning }

public enum WarningSeverity { Info, Warning, Critical }

public sealed record PlanWarning(WarningSeverity Severity, string Message, ElementLocation? Location = null);

/// <summary>Operación individual del plan de cambios. Se puede revisar antes de aplicarse.</summary>
public sealed class PlannedOperation
{
    public required string Id { get; set; }
    public required OperationKind Kind { get; init; }
    public required OperationStatus Status { get; init; }
    public required ElementLocation Location { get; init; }
    public string Property { get; init; } = "";
    public string Before { get; init; } = "";
    public string After { get; init; } = "";
    public string Reason { get; init; } = "";
    /// <summary>El usuario puede desactivar operaciones concretas durante la revisión.</summary>
    public bool Enabled { get; set; } = true;
    internal Action? ApplyAction { get; init; }
    internal List<AuthorizedChange> Authorized { get; init; } = [];

    public static string KindLabel(OperationKind k) => k switch
    {
        OperationKind.Color => "Color de visual",
        OperationKind.ThemeColor => "Color del tema",
        OperationKind.ThemeFreeze => "Conservación de apariencia",
        OperationKind.Image => "Imagen",
        OperationKind.ImageResourceCopy => "Copia de recurso",
        OperationKind.Position => "Geometría de logotipo",
        OperationKind.Text => "Texto",
        OperationKind.PageName => "Nombre de página",
        OperationKind.ThemeOverlay => "Tema JSON",
        OperationKind.VisualLock => "Bloqueo de colores",
        _ => k.ToString(),
    };

    public static string StatusLabel(OperationStatus s) => s switch
    {
        OperationStatus.Apply => "Se aplicará",
        OperationStatus.Protected => "Protegido",
        OperationStatus.Excluded => "Excluido",
        OperationStatus.Unsupported => "No compatible",
        OperationStatus.Warning => "Advertencia",
        _ => s.ToString(),
    };
}

/// <summary>Cambio autorizado: archivo (o JSON incrustado) y ruta JSON (prefijo). Ruta vacía = archivo completo.</summary>
public sealed record AuthorizedChange(string FileKey, string Path)
{
    public static string KeyOf(JsonUnit unit) => unit.Parent is null ? unit.FilePath : $"{KeyOf(unit.Parent)}#{unit.Owner!.GetPath()}.{unit.OwnerProperty}";

    public bool Covers(string fileKey, string path)
    {
        if (!string.Equals(FileKey, fileKey, StringComparison.Ordinal)) return false;
        if (Path.Length == 0 || Path == "$") return true;
        return path == Path || path.StartsWith(Path + ".", StringComparison.Ordinal) || path.StartsWith(Path + "[", StringComparison.Ordinal);
    }
}

public sealed class ChangePlan
{
    public List<PlannedOperation> Operations { get; } = [];
    public List<PlanWarning> Warnings { get; } = [];
    public IEnumerable<PlannedOperation> ToApply => Operations.Where(o => o.Status == OperationStatus.Apply && o.Enabled);
    public int ApplyCount => ToApply.Count();
    public int ProtectedCount => Operations.Count(o => o.Status == OperationStatus.Protected);
    public int ExcludedCount => Operations.Count(o => o.Status == OperationStatus.Excluded);
    public bool HasCritical => Warnings.Any(w => w.Severity == WarningSeverity.Critical);
    public IReadOnlyList<string> AffectedPages => ToApply.Select(o => o.Location.PageName).Where(p => p != null).Distinct().ToList()!;
    public int AffectedVisuals => ToApply.Where(o => o.Location.VisualId != null).Select(o => o.Location.PageId + "/" + o.Location.VisualId).Distinct().Count();
}
