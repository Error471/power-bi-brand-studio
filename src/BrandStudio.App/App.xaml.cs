using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using BrandStudio.App.Services;
using BrandStudio.App.ViewModels;
using BrandStudio.App.Views;
using BrandStudio.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace BrandStudio.App;

public partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;
    public static AppServices Core => Services.GetRequiredService<AppServices>();
    public static ShellViewModel Shell => Services.GetRequiredService<ShellViewModel>();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Información sobre herramientas: la primera espera medio segundo; mientras una está abierta, las vecinas se
        // muestran al instante (como «Warm Tooltip» de React Bits)
        System.Windows.Controls.ToolTipService.InitialShowDelayProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(500));
        System.Windows.Controls.ToolTipService.BetweenShowDelayProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(0));
        DispatcherUnhandledException += OnUiException;
        AppDomain.CurrentDomain.UnhandledException += (_, a) => TryLog("Excepción no controlada", a.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, a) => { TryLog("Tarea no observada", a.Exception); a.SetObserved(); };

        var st = Array.IndexOf(e.Args, "--self-test");
        if (st >= 0)
        {
            var output = st + 1 < e.Args.Length ? e.Args[st + 1] : Path.Combine(Path.GetTempPath(), "PowerBIBrandStudio.selftest.json");
            Shutdown(BrandStudio.App.Services.SelfTest.Run(this, output));
            return;
        }

        AppPaths paths;
        try { paths = AppPaths.Resolve(Environment.GetEnvironmentVariable("BRANDSTUDIO_DATA")); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show("No se puede crear la carpeta de datos de la aplicación: " + ex.Message, "Power BI Brand Studio", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        var sc = new ServiceCollection();
        sc.AddSingleton(paths);
        sc.AddSingleton<AppServices>();
        sc.AddSingleton<ShellViewModel>();
        sc.AddSingleton<HomeViewModel>();
        sc.AddSingleton<WizardViewModel>();
        sc.AddSingleton<ClientsViewModel>();
        sc.AddSingleton<ThemesViewModel>();
        sc.AddSingleton<HistoryViewModel>();
        sc.AddSingleton<SettingsViewModel>();
        sc.AddSingleton<DiagnosticsViewModel>();
        sc.AddSingleton<AboutViewModel>();
        Services = sc.BuildServiceProvider();

        var core = Core;
        ApplyLanguage(core.Settings.Language);
        core.Log.Info("App", $"Inicio · versión {typeof(App).Assembly.GetName().Version} · datos {(paths.IsPortable ? "portables" : "locales")}");
        // Recuperación ante cierres inesperados: trabajos temporales abandonados
        if (core.Settings.AutoCleanTemp)
        {
            var removed = paths.CleanStaleTemp(TimeSpan.FromHours(6));
            if (removed > 0) core.Log.Info("App", $"Eliminados {removed} trabajos temporales abandonados.");
        }
        core.Log.Prune();
        try { core.History.PruneOlderThan(core.Settings.HistoryRetentionDays); } catch (Exception ex) when (ex is IOException or Microsoft.Data.Sqlite.SqliteException) { }

        var window = new MainWindow { DataContext = Shell };
        MainWindow = window;
        window.Show();
        var startFile = e.Args.FirstOrDefault(a => File.Exists(a) && (a.EndsWith(".pbix", StringComparison.OrdinalIgnoreCase) || a.EndsWith(".pbip", StringComparison.OrdinalIgnoreCase)));
        Shell.NavigateTo(startFile != null ? PageKey.NewReport : PageKey.Home, startFile);
    }

    public static void ApplyLanguage(string culture)
    {
        var dicts = Current.Resources.MergedDictionaries;
        var existing = dicts.FirstOrDefault(d => d.Source?.OriginalString.Contains("Localization/Strings.", StringComparison.Ordinal) == true);
        var file = culture.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "Strings.en-US.xaml" : "Strings.es-ES.xaml";
        var dict = new ResourceDictionary { Source = new Uri($"Localization/{file}", UriKind.Relative) };
        if (existing != null) dicts[dicts.IndexOf(existing)] = dict;
        else dicts.Add(dict);
        var ci = CultureInfo.GetCultureInfo(culture.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "en-US" : "es-ES");
        CultureInfo.DefaultThreadCurrentCulture = ci;
        CultureInfo.DefaultThreadCurrentUICulture = ci;
        Thread.CurrentThread.CurrentCulture = ci;
        Thread.CurrentThread.CurrentUICulture = ci;
    }

    private void OnUiException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        TryLog("Error de interfaz", e.Exception);
        e.Handled = true;
        try { Dialogs.Error("Se ha producido un error inesperado", e.Exception.Message + "\n\nLa operación se ha interrumpido sin modificar los informes originales. Consulte el registro en Diagnóstico."); }
        catch (InvalidOperationException) { }
    }

    private static void TryLog(string msg, Exception? ex)
    {
        try { Core.Log.Error("App", msg, ex); } catch (Exception) { /* sin registro disponible */ }
    }
}
