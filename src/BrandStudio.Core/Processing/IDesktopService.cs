namespace BrandStudio.Core.Processing;

public enum DesktopEdition { NotFound, Store, Traditional, Manual }

public sealed record DesktopInstallation(DesktopEdition Edition, string? ExecutablePath, string? Version, string? Detail)
{
    public bool IsInstalled => Edition != DesktopEdition.NotFound && ExecutablePath != null;
    public string EditionLabel => Edition switch
    {
        DesktopEdition.Store => "Microsoft Store",
        DesktopEdition.Traditional => "Instalación tradicional",
        DesktopEdition.Manual => "Ubicación manual",
        _ => "No instalado",
    };
}

public enum DesktopOutcome { Opened, OpenFailed, Saved, InterventionRequired, Timeout, NotAvailable, Cancelled, Error }

public sealed record DesktopResult(DesktopOutcome Outcome, string Message, TimeSpan Duration)
{
    public bool Success => Outcome is DesktopOutcome.Opened or DesktopOutcome.Saved;
}

/// <summary>Solicitud de intervención del usuario en Power BI Desktop (credenciales, etiqueta de confidencialidad, diálogo desconocido).</summary>
public sealed record InterventionRequest(string Title, string Instructions, string? DialogName);

/// <summary>
/// Contrato del módulo de automatización de Power BI Desktop. La implementación solo controla instancias
/// iniciadas por la propia aplicación, de una en una, y nunca guarda cambios en informes abiertos por el usuario.
/// </summary>
public interface IDesktopService
{
    DesktopInstallation Detect();

    /// <summary>Abre el archivo en una instancia nueva, espera a que cargue y detecta errores de apertura. Cierra la instancia sin guardar.</summary>
    Task<DesktopResult> OpenAndValidateAsync(string path, TimeSpan timeout, Func<InterventionRequest, Task<bool>>? onIntervention, CancellationToken ct);

    /// <summary>Abre el archivo y lo guarda con Power BI Desktop (regenera las partes de seguridad del paquete). Cierra la instancia.</summary>
    Task<DesktopResult> OpenAndSaveAsync(string pbixPath, TimeSpan timeout, Func<InterventionRequest, Task<bool>>? onIntervention, CancellationToken ct);

    /// <summary>Abre un proyecto PBIP y lo guarda como PBIX en la ruta indicada (Archivo › Guardar como).</summary>
    Task<DesktopResult> SaveProjectAsPbixAsync(string pbipPath, string targetPbix, TimeSpan timeout, Func<InterventionRequest, Task<bool>>? onIntervention, CancellationToken ct);

    /// <summary>Abre un archivo en Power BI Desktop para el usuario (sin control posterior).</summary>
    void OpenForUser(string path);
}
