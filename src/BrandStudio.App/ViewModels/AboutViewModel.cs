using System.Reflection;
using BrandStudio.App.Services;
using CommunityToolkit.Mvvm.Input;

namespace BrandStudio.App.ViewModels;

public sealed record ThirdPartyComponent(string Name, string License, string Purpose);

public sealed partial class AboutViewModel(AppServices app) : PageViewModel
{
    public AppServices App { get; } = app;
    public override string Title => "Acerca de";
    public override string Subtitle => "Información de la aplicación, privacidad y licencias.";

    public string Version
    {
        get
        {
            var asm = typeof(AboutViewModel).Assembly;
            var info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrEmpty(info)) return "Versión " + info.Split('+')[0];
            return "Versión " + (asm.GetName().Version?.ToString(3) ?? "1.0.0");
        }
    }

    public string Runtime => System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription + " · Windows x64";
    public string DataFolder => App.Paths.Root;
    public string StorageMode => App.Paths.IsPortable ? "Modo portable" : "Modo local";
    public int Year => Math.Max(2026, DateTime.Now.Year);

    public IReadOnlyList<ThirdPartyComponent> Components { get; } =
    [
        new(".NET y WPF", "MIT", "Plataforma de ejecución e interfaz de usuario (incluida en el ejecutable autocontenido)."),
        new("CommunityToolkit.Mvvm", "MIT", "Patrón MVVM: propiedades observables y comandos."),
        new("Microsoft.Extensions.DependencyInjection", "MIT", "Inyección de dependencias."),
        new("Microsoft.Data.Sqlite", "MIT", "Acceso a la base de datos local del historial."),
        new("SQLitePCLRaw (e_sqlite3)", "Apache-2.0", "Motor SQLite nativo empaquetado."),
        new("dooicons", "Uso libre según el sitio (licencia no indicada)", "Iconos de la interfaz (estilo de trazo), dooicons.vercel.app, convertidos a geometría vectorial."),
        new("Segoe UI y Segoe Fluent Icons", "Fuentes del sistema Windows", "Tipografía e iconos de la barra de título (no se redistribuyen)."),
    ];

    [RelayCommand]
    private void OpenDataFolder() => Dialogs.OpenInExplorer(App.Paths.Root);

    [RelayCommand]
    private void OpenLogs() => Dialogs.OpenInExplorer(App.Paths.Logs);
}
