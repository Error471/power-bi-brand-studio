using System.Collections.ObjectModel;
using System.Windows.Threading;
using BrandStudio.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;

namespace BrandStudio.App.ViewModels;

public enum PageKey { Home, NewReport, Clients, Themes, History, Settings, Diagnostics, About }

/// <summary>Base de las páginas navegables.</summary>
public abstract partial class PageViewModel : ObservableObject
{
    public abstract string Title { get; }
    public virtual string Subtitle => "";
    /// <summary>Se invoca cada vez que se navega a la página (con un parámetro opcional).</summary>
    public virtual void OnNavigatedTo(object? parameter) { }
    /// <summary>Permite impedir la navegación (p. ej. durante un procesamiento).</summary>
    public virtual bool CanLeave() => true;
}

public enum ToastKind { Info, Success, Warning, Error }

public sealed record Toast(string Message, ToastKind Kind);

public sealed partial class ShellViewModel : ObservableObject
{
    private readonly IServiceProvider _sp;
    private readonly Dictionary<PageKey, PageViewModel> _cache = [];

    [ObservableProperty] private PageViewModel? _current;
    [ObservableProperty] private PageKey _currentKey = PageKey.Home;
    [ObservableProperty] private string _desktopStatus = "";
    [ObservableProperty] private bool _desktopInstalled;
    [ObservableProperty] private string _storageMode = "";
    /// <summary>Menú lateral contraído: solo iconos (se recuerda entre sesiones).</summary>
    [ObservableProperty] private bool _isNavCollapsed;

    public ObservableCollection<Toast> Toasts { get; } = [];
    public AppServices App { get; }

    public ShellViewModel(IServiceProvider sp, AppServices app)
    {
        _sp = sp;
        App = app;
        StorageMode = app.Paths.IsPortable ? "Modo portable" : "Datos locales";
        _isNavCollapsed = app.Settings.NavCollapsed;
        RefreshDesktopStatus();
        app.SettingsChanged += RefreshDesktopStatus;
    }

    [RelayCommand]
    private void ToggleNav()
    {
        IsNavCollapsed = !IsNavCollapsed;
        App.Settings.NavCollapsed = IsNavCollapsed;
        try { App.SaveSettings(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* preferencia visual: no bloquea */ }
    }

    public void RefreshDesktopStatus()
    {
        var d = App.RefreshDesktop();
        DesktopInstalled = d.IsInstalled;
        DesktopStatus = d.IsInstalled ? $"Power BI Desktop {d.Version}" : "Power BI Desktop no detectado";
    }

    private PageViewModel Resolve(PageKey key)
    {
        if (_cache.TryGetValue(key, out var vm)) return vm;
        vm = key switch
        {
            PageKey.Home => _sp.GetRequiredService<HomeViewModel>(),
            PageKey.NewReport => _sp.GetRequiredService<WizardViewModel>(),
            PageKey.Clients => _sp.GetRequiredService<ClientsViewModel>(),
            PageKey.Themes => _sp.GetRequiredService<ThemesViewModel>(),
            PageKey.History => _sp.GetRequiredService<HistoryViewModel>(),
            PageKey.Settings => _sp.GetRequiredService<SettingsViewModel>(),
            PageKey.Diagnostics => _sp.GetRequiredService<DiagnosticsViewModel>(),
            _ => _sp.GetRequiredService<AboutViewModel>(),
        };
        _cache[key] = vm;
        return vm;
    }

    [RelayCommand]
    public void Navigate(PageKey key) => NavigateTo(key, null);

    public void NavigateTo(PageKey key, object? parameter)
    {
        if (Current != null && !ReferenceEquals(Current, Resolve(key)) && !Current.CanLeave()) { OnPropertyChanged(nameof(CurrentKey)); return; }
        var vm = Resolve(key);
        CurrentKey = key;
        Current = vm;
        vm.OnNavigatedTo(parameter);
    }

    public void Notify(string message, ToastKind kind = ToastKind.Info)
    {
        var t = new Toast(message, kind);
        Toasts.Add(t);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(kind == ToastKind.Error ? 8 : 4.5) };
        timer.Tick += (_, _) => { timer.Stop(); Toasts.Remove(t); };
        timer.Start();
    }

    [RelayCommand]
    private void DismissToast(Toast t) => Toasts.Remove(t);
}
