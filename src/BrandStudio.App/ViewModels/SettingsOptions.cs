using BrandStudio.Core.Processing;
using BrandStudio.Infrastructure;

namespace BrandStudio.App.ViewModels;

/// <summary>Opción con etiqueta legible para ComboBox enlazados a enumeraciones.</summary>
public sealed record LabeledOption<T>(T Value, string Label, string Description = "")
{
    public override string ToString() => Label;
}

/// <summary>Listas de opciones compartidas por Configuración e Historial.</summary>
public static class SettingsOptions
{
    public static IReadOnlyList<LabeledOption<ValidationLevel>> ValidationLevels { get; } =
    [
        new(ValidationLevel.Structural, "Estructural", "Valida estructura, modificaciones y modelo sin abrir Power BI Desktop. El resultado queda pendiente de validación manual."),
        new(ValidationLevel.OpenInDesktop, "Abrir en Power BI Desktop", "Además abre el PBIX generado en Power BI Desktop para detectar errores de apertura."),
        new(ValidationLevel.OpenAndSaveInDesktop, "Abrir y guardar en Power BI Desktop (recomendado)", "Además guarda el resultado con Power BI Desktop para regenerar sus partes de seguridad."),
    ];

    public static IReadOnlyList<LabeledOption<OverwritePolicy>> OverwritePolicies { get; } =
    [
        new(OverwritePolicy.CreateUnique, "Crear un nombre nuevo", "Añade un sufijo numérico si el archivo ya existe."),
        new(OverwritePolicy.Overwrite, "Sobrescribir el archivo existente", "Reemplaza un resultado anterior con el mismo nombre (nunca el original)."),
        new(OverwritePolicy.Fail, "No generar y avisar", "El trabajo falla si ya existe un archivo con ese nombre."),
    ];

    public static IReadOnlyList<LabeledOption<LogLevel>> LogLevels { get; } =
    [
        new(LogLevel.Error, "Solo errores"),
        new(LogLevel.Warning, "Advertencias y errores"),
        new(LogLevel.Information, "Información (recomendado)"),
        new(LogLevel.Debug, "Depuración detallada"),
    ];

    public static IReadOnlyList<LabeledOption<string>> Languages { get; } =
    [
        new("es-ES", "Español"),
        new("en-US", "English"),
    ];

    public static IReadOnlyList<LabeledOption<JobStatus?>> StatusFilters { get; } =
    [
        new(null, "Todos los estados"),
        new(JobStatus.Validated, JobLabels.Status(JobStatus.Validated)),
        new(JobStatus.CompletedWithWarnings, JobLabels.Status(JobStatus.CompletedWithWarnings)),
        new(JobStatus.PendingManualValidation, JobLabels.Status(JobStatus.PendingManualValidation)),
        new(JobStatus.Failed, JobLabels.Status(JobStatus.Failed)),
        new(JobStatus.Cancelled, JobLabels.Status(JobStatus.Cancelled)),
    ];
}
