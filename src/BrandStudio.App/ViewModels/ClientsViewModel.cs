using System.Collections.ObjectModel;
using BrandStudio.App.Services;
using BrandStudio.Core.Common;
using BrandStudio.Core.Profiles;
using BrandStudio.Core.Themes;
using BrandStudio.Infrastructure;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BrandStudio.App.ViewModels;

/// <summary>Gestor de perfiles corporativos de clientes.</summary>
public sealed partial class ClientsViewModel(AppServices app) : PageViewModel
{
    public AppServices App { get; } = app;
    public override string Title => "Clientes";
    public override string Subtitle => "Perfiles corporativos reutilizables: logotipos, paletas, textos y excepciones.";

    private List<ProfileListItem> _all = [];
    public ObservableCollection<ProfileListItem> Profiles { get; } = [];
    public ObservableCollection<StoredTheme> LibraryThemes { get; } = [];

    [ObservableProperty] private string _search = "";
    [ObservableProperty] private ProfileListItem? _selected;
    [ObservableProperty] private ProfileEditorViewModel? _editor;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isThemePickerOpen;
    [ObservableProperty] private StoredTheme? _pickedTheme;
    private bool _suppressSelection;

    public bool HasProfiles => _all.Count > 0;
    public bool HasNoResults => _all.Count > 0 && Profiles.Count == 0;
    public string CountLabel => _all.Count == 1 ? "1 cliente" : $"{_all.Count} clientes";

    private static ShellViewModel Shell => global::BrandStudio.App.App.Shell;

    public override void OnNavigatedTo(object? parameter)
    {
        Reload(Editor?.Id ?? (parameter as BrandProfile)?.Id ?? parameter as string);
    }

    public override bool CanLeave() => ConfirmDiscard();

    private bool ConfirmDiscard()
    {
        if (Editor is not { IsDirty: true }) return true;
        return Dialogs.Confirm("Cambios sin guardar", $"El perfil «{Editor.Title}» tiene cambios sin guardar. ¿Descartarlos?", "Descartar", destructive: true);
    }

    private void Reload(string? selectId = null)
    {
        try { _all = App.Profiles.LoadAll().Select(p => new ProfileListItem(p)).ToList(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _all = []; Shell.Notify("No se pudo leer la carpeta de perfiles: " + ex.Message, ToastKind.Error); }
        ApplyFilter();
        if (Editor is { IsNew: true }) return;
        var target = selectId != null ? Profiles.FirstOrDefault(p => p.Id == selectId) : null;
        _suppressSelection = true;
        Selected = target ?? (Editor == null ? Profiles.FirstOrDefault() : Profiles.FirstOrDefault(p => p.Id == Editor.Id));
        _suppressSelection = false;
        if (Editor is { IsDirty: true } && Editor.Id == Selected?.Id) return;
        Editor = Selected != null ? new ProfileEditorViewModel(Selected.Profile, false) : null;
    }

    private void ApplyFilter()
    {
        var keep = Selected;
        Profiles.Clear();
        foreach (var p in _all.Where(p => p.Matches(Search))) Profiles.Add(p);
        OnPropertyChanged(nameof(HasProfiles));
        OnPropertyChanged(nameof(HasNoResults));
        OnPropertyChanged(nameof(CountLabel));
        if (keep != null && Profiles.Contains(keep)) { _suppressSelection = true; Selected = keep; _suppressSelection = false; }
    }

    partial void OnSearchChanged(string value) => ApplyFilter();


    partial void OnSelectedChanged(ProfileListItem? oldValue, ProfileListItem? newValue)
    {
        if (_suppressSelection || newValue is null) return;
        if (Editor != null && Editor.Id == newValue.Id) return;
        if (!ConfirmDiscard())
        {
            // Restaurar la selección anterior sin perder los cambios
            System.Windows.Application.Current.Dispatcher.BeginInvoke(() =>
            {
                _suppressSelection = true;
                Selected = Profiles.FirstOrDefault(p => p.Id == Editor?.Id);
                _suppressSelection = false;
            });
            return;
        }
        Editor = new ProfileEditorViewModel(newValue.Profile, false);
    }

    [RelayCommand]
    private void New()
    {
        if (!ConfirmDiscard()) return;
        var p = new BrandProfile { ClientName = "Nuevo cliente" };
        _suppressSelection = true;
        Selected = null;
        _suppressSelection = false;
        Editor = new ProfileEditorViewModel(p, true);
    }

    [RelayCommand]
    private void Save()
    {
        if (Editor is null) return;
        if (string.IsNullOrWhiteSpace(Editor.ClientName))
        {
            Dialogs.Error("Falta el nombre del cliente", "Indique el nombre del cliente antes de guardar el perfil.");
            Editor.Section = ProfileSection.General;
            return;
        }
        try
        {
            var p = Editor.BuildProfile();
            App.Profiles.Save(p);
            Editor.MarkSaved(p);
            Shell.Notify($"Perfil «{p.DisplayName}» guardado.", ToastKind.Success);
            App.NotifyDataChanged();
            var id = p.Id;
            var section = Editor.Section;
            Editor = null;
            Reload(id);
            if (Editor != null) Editor.Section = section;
        }
        catch (BrandStudioException ex) { Dialogs.Error("No se pudo guardar el perfil", ex.Message); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Dialogs.Error("No se pudo guardar el perfil", ex.Message); }
    }

    [RelayCommand]
    private void Revert()
    {
        if (Editor is null) return;
        if (Editor.IsNew) { Editor = null; Reload(); return; }
        if (!Dialogs.Confirm("Descartar cambios", "Se restaurará la última versión guardada del perfil.", "Descartar", destructive: true)) return;
        var id = Editor.Id;
        Editor = null;
        Reload(id);
    }

    [RelayCommand]
    private void Duplicate(ProfileListItem? item)
    {
        item ??= Selected;
        if (item is null || !ConfirmDiscard()) return;
        try
        {
            var copy = item.Profile.Duplicate(item.Profile.ClientName + " (copia)");
            copy.CommercialName = string.IsNullOrWhiteSpace(item.Profile.CommercialName) ? "" : item.Profile.CommercialName + " (copia)";
            App.Profiles.Save(copy);
            Editor = null;
            Reload(copy.Id);
            Shell.Notify($"Perfil duplicado como «{copy.DisplayName}».", ToastKind.Success);
        }
        catch (Exception ex) when (ex is BrandStudioException or IOException or UnauthorizedAccessException) { Dialogs.Error("No se pudo duplicar el perfil", ex.Message); }
    }

    [RelayCommand]
    private void Delete(ProfileListItem? item)
    {
        item ??= Selected;
        if (item is null)
        {
            if (Editor is { IsNew: true }) { Editor = null; Reload(); }
            return;
        }
        if (!Dialogs.Confirm("Eliminar perfil", $"Se eliminará el perfil «{item.DisplayName}» con sus logotipos. Los informes ya generados no se verán afectados. Esta acción no se puede deshacer.", "Eliminar", destructive: true))
            return;
        try
        {
            App.Profiles.Delete(item.Id);
            App.Settings.RecentProfiles.Remove(item.Id);
            App.SaveSettings();
            Editor = null;
            Reload();
            Shell.Notify($"Perfil «{item.DisplayName}» eliminado.");
        }
        catch (Exception ex) when (ex is BrandStudioException or IOException or UnauthorizedAccessException) { Dialogs.Error("No se pudo eliminar el perfil", ex.Message); }
    }

    [RelayCommand]
    private async Task Import()
    {
        var files = Dialogs.OpenFiles(Dialogs.ProfileFilter, multi: true, title: "Importar perfiles");
        if (files.Length == 0) return;
        IsBusy = true;
        var imported = new List<BrandProfile>();
        var errors = new List<string>();
        try
        {
            foreach (var f in files)
            {
                try { imported.Add(await Task.Run(() => App.Profiles.Import(f))); }
                catch (Exception ex) when (ex is BrandStudioException or IOException or UnauthorizedAccessException) { errors.Add($"{Path.GetFileName(f)}: {ex.Message}"); }
            }
        }
        finally { IsBusy = false; }
        if (imported.Count > 0)
        {
            if (ConfirmDiscard()) { Editor = null; Reload(imported[^1].Id); } else Reload();
            Shell.Notify(imported.Count == 1 ? $"Perfil «{imported[0].DisplayName}» importado y validado." : $"{imported.Count} perfiles importados y validados.", ToastKind.Success);
            App.NotifyDataChanged();
        }
        if (errors.Count > 0) Dialogs.Error("Algunos paquetes no se han importado", string.Join("\n", errors));
    }

    [RelayCommand]
    private async Task Export(ProfileListItem? item)
    {
        BrandProfile? profile = item?.Profile;
        if (profile is null)
        {
            if (Editor is null) return;
            if (Editor.IsDirty && Dialogs.Confirm("Exportar con cambios", "El perfil tiene cambios sin guardar. ¿Guardarlos antes de exportar?", "Guardar y exportar"))
            {
                Save();
                if (Editor is { IsDirty: true }) return;
            }
            profile = Selected?.Profile ?? (Editor != null ? Editor.BuildProfile() : null);
        }
        if (profile is null) return;
        var dest = Dialogs.SaveFile(Dialogs.ProfileFilter, PathSafety.SanitizeFileName(profile.DisplayName) + ProfileStore.PackageExtension, "Exportar perfil");
        if (dest is null) return;
        IsBusy = true;
        try
        {
            await Task.Run(() => ProfileStore.Export(profile, dest));
            Shell.Notify($"Perfil exportado a {Path.GetFileName(dest)} (incluye logotipos).", ToastKind.Success);
        }
        catch (Exception ex) when (ex is BrandStudioException or IOException or UnauthorizedAccessException) { Dialogs.Error("No se pudo exportar el perfil", ex.Message); }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private void UseInNewReport()
    {
        if (Editor is null) return;
        if (Editor.IsDirty)
        {
            if (!Dialogs.Confirm("Guardar antes de usar", "El perfil tiene cambios sin guardar. Se guardará antes de abrir el asistente.", "Guardar y continuar")) return;
            Save();
            if (Editor is { IsDirty: true }) return;
        }
        var profile = Selected?.Profile;
        if (profile is null) return;
        App.Settings.AddRecentProfile(profile.Id);
        App.SaveSettings();
        Shell.NavigateTo(PageKey.NewReport, profile);
    }

    [RelayCommand]
    private void OpenThemePicker()
    {
        LibraryThemes.Clear();
        try { foreach (var t in App.Themes.List()) LibraryThemes.Add(t); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Shell.Notify(ex.Message, ToastKind.Error); }
        PickedTheme = LibraryThemes.FirstOrDefault();
        IsThemePickerOpen = true;
    }

    [RelayCommand] private void CloseThemePicker() => IsThemePickerOpen = false;

    [RelayCommand]
    private void ConfirmThemePicker()
    {
        if (Editor is null || PickedTheme is null) { IsThemePickerOpen = false; return; }
        try
        {
            Editor.SetTheme(ThemeDocument.Load(PickedTheme.FilePath));
            IsThemePickerOpen = false;
        }
        catch (Exception ex) when (ex is BrandStudioException or IOException or UnauthorizedAccessException) { Dialogs.Error("No se pudo leer el tema", ex.Message); }
    }

    [RelayCommand]
    private void GoToThemes() => Shell.NavigateTo(PageKey.Themes, null);
}
