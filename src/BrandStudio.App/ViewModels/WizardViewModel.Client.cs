using System.Collections.ObjectModel;
using BrandStudio.App.Services;
using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.Processing;
using BrandStudio.Core.Profiles;
using BrandStudio.Infrastructure;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BrandStudio.App.ViewModels;

public sealed partial class WizardViewModel
{
    public ObservableCollection<BrandProfile> Profiles { get; } = [];
    [ObservableProperty] private BrandProfile? _selectedProfile;
    [ObservableProperty] private string _clientName = "";
    [ObservableProperty] private string _outputFolder = "";
    [ObservableProperty] private string _outputFileName = "";
    [ObservableProperty] private string _namingPattern = OutputNaming.DefaultPattern;
    [ObservableProperty] private bool _autoName = true;
    [ObservableProperty] private ValidationLevel _validationLevel = ValidationLevel.OpenAndSaveInDesktop;
    [ObservableProperty] private string? _themeOverlayJson;
    private BrandProfile? PendingProfile { get; set; }
    private HistoryStore.JsonDocumentWrapper? PendingRepeat { get; set; }
    private bool _applyingProfile;

    public string ProfileName => SelectedProfile?.ClientName ?? "Configuración manual";
    public bool IsManual => SelectedProfile is null;
    public string OutputPathPreview => Path.Combine(OutputFolder, OutputFileName);
    public bool OutputExists => OutputFileName.Length > 0 && File.Exists(OutputPathPreview);
    public IReadOnlyList<NamingToken> NamingTokens { get; } = OutputNaming.Tokens.Select(t => new NamingToken(t.Token, t.Description)).ToList();

    private void ProfilesInit()
    {
        OutputFolder = App.Settings.EffectiveOutputFolder;
        NamingPattern = App.Settings.NamingPattern;
        ValidationLevel = App.Settings.ValidationLevel;
        ProtectSemantic = App.Settings.ProtectSemanticColors;
        ProtectConditional = App.Settings.ProtectConditionalFormatting;
    }

    public void RefreshProfiles()
    {
        var selectedId = SelectedProfile?.Id;
        Profiles.Clear();
        try
        {
            var all = App.Profiles.LoadAll();
            var recent = App.Settings.RecentProfiles;
            foreach (var p in all.OrderBy(p => recent.IndexOf(p.Id) is var i && i >= 0 ? i : int.MaxValue).ThenBy(p => p.ClientName, StringComparer.CurrentCultureIgnoreCase))
                Profiles.Add(p);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.Log.Warn("Perfiles", ex.Message); }
        if (selectedId != null)
        {
            _applyingProfile = true;
            SelectedProfile = Profiles.FirstOrDefault(p => p.Id == selectedId);
            _applyingProfile = false;
        }
    }

    partial void OnSelectedProfileChanged(BrandProfile? value)
    {
        OnPropertyChanged(nameof(ProfileName));
        OnPropertyChanged(nameof(IsManual));
        if (_applyingProfile || value is null) return;
        ClientName = value.CommercialName.Length > 0 ? value.CommercialName : value.ClientName;
        NamingPattern = value.Generation.NamingPattern;
        ValidationLevel = value.Generation.ValidationLevel;
        if (Analysis != null) ApplyProfile(value);
        App.Settings.AddRecentProfile(value.Id);
        App.SaveSettings();
    }

    private void ApplyProfile(BrandProfile profile)
    {
        if (Analysis is null) return;
        var cfg = profile.ToConfiguration(Analysis);
        ApplyConfiguration(cfg);
        LoadPaletteFrom(profile.Palette);
        Method = profile.ColorMethod;
        App.Shell().Notify($"Perfil «{profile.ClientName}» aplicado: {cfg.ColorMappings.Count} correspondencia(s) de color, {cfg.Images.Count} logotipo(s), {cfg.TextRules.Count} regla(s) de texto.", ToastKind.Success);
    }

    private void ApplyPendingProfileOrRepeat()
    {
        if (PendingRepeat is { } r)
        {
            PendingRepeat = null;
            ClientName = r.ClientName;
            ValidationLevel = r.ValidationLevel;
            if (r.ProfileId != null)
            {
                _applyingProfile = true;
                SelectedProfile = Profiles.FirstOrDefault(p => p.Id == r.ProfileId);
                _applyingProfile = false;
            }
            ApplyConfiguration(r.Configuration);
            UpdateOutputName();
            App.Shell().Notify("Se ha restaurado la configuración de la operación anterior. Revise los pasos antes de generar.", ToastKind.Info);
        }
        else if (PendingProfile is { } p)
        {
            PendingProfile = null;
            SelectedProfile = Profiles.FirstOrDefault(x => x.Id == p.Id) ?? p;
        }
    }

    partial void OnClientNameChanged(string value) { if (AutoName) UpdateOutputName(); RefreshNav(); }
    partial void OnNamingPatternChanged(string value) { if (AutoName) UpdateOutputName(); }
    partial void OnAutoNameChanged(bool value) { if (value) UpdateOutputName(); }
    partial void OnOutputFolderChanged(string value) => RaiseOutput();
    partial void OnOutputFileNameChanged(string value) { RaiseOutput(); RefreshNav(); }

    private void RaiseOutput()
    {
        OnPropertyChanged(nameof(OutputPathPreview));
        OnPropertyChanged(nameof(OutputExists));
    }

    private void UpdateOutputName()
    {
        if (SourcePath is null) return;
        var client = ClientName.Trim().Length > 0 ? ClientName.Trim() : "Cliente";
        try { OutputFileName = OutputNaming.Build(NamingPattern, SourcePath, client, SelectedProfile?.ClientName ?? ""); }
        catch (Exception) { OutputFileName = OutputNaming.Build(OutputNaming.DefaultPattern, SourcePath, client); }
    }

    private void ApplyNamingIfAuto()
    {
        if (!OutputFileName.EndsWith(".pbix", StringComparison.OrdinalIgnoreCase)) OutputFileName += ".pbix";
        OutputFileName = BrandStudio.Core.Common.PathSafety.SanitizeFileName(OutputFileName);
    }

    [RelayCommand]
    private void BrowseOutputFolder()
    {
        var f = Dialogs.OpenFolder("Carpeta de destino del informe generado", OutputFolder);
        if (f != null) OutputFolder = f;
    }

    [RelayCommand]
    private void UseManualConfiguration()
    {
        _applyingProfile = true;
        SelectedProfile = null;
        _applyingProfile = false;
        OnPropertyChanged(nameof(ProfileName));
    }

    [RelayCommand]
    private void ManageProfiles() => App.Shell().NavigateTo(PageKey.Clients, null);

    /// <summary>Guarda la configuración actual del asistente como perfil de cliente reutilizable.</summary>
    [RelayCommand]
    private void SaveAsProfile()
    {
        if (Analysis is null) return;
        var name = ClientName.Trim();
        if (name.Length == 0) { App.Shell().Notify("Indique primero el nombre del cliente.", ToastKind.Warning); return; }
        var existing = SelectedProfile;
        var p = existing ?? new BrandProfile { ClientName = name, CommercialName = name };
        if (existing != null && !Dialogs.Confirm("Actualizar perfil", $"Se actualizará el perfil «{existing.ClientName}» con los colores, logotipos, textos y excepciones configurados en este asistente.", "Actualizar")) return;
        var cfg = BuildConfiguration(forProfile: true);
        p.ColorMethod = Method;
        p.Palette = CurrentPalette();
        p.ColorMappings = cfg.ColorMappings.Select(m => new ColorMapping { Source = m.Source, Target = m.Target, Enabled = m.Enabled, Note = m.Note }).ToList();
        p.ProtectedColors = cfg.ProtectedColors.ToList();
        p.ProtectSemanticColors = ProtectSemantic;
        p.ProtectConditionalFormatting = ProtectConditional;
        p.TextRules = cfg.TextRules.ToList();
        p.IncludePageNamesInText = IncludePageNames;
        p.Exceptions.IncludeHiddenPages = IncludeHiddenPages;
        p.Exceptions.ExcludedPageNames = Analysis.Document.Pages.Where(pg => cfg.Scope.ExcludedPages.Contains(pg.Id)).Select(pg => pg.DisplayName).ToList();
        p.Exceptions.ExcludedCategories = cfg.Scope.ExcludedCategories.ToList();
        p.Exceptions.ExcludedParts = cfg.Scope.ExcludedParts.ToList();
        p.Exceptions.ExcludedVisualTypes = cfg.Scope.ExcludedVisualTypes.ToList();
        p.Generation.NamingPattern = NamingPattern;
        p.Generation.ValidationLevel = ValidationLevel;
        p.Generation.ApplyColorsToTheme = ApplyToTheme;
        p.Generation.ApplyColorsToVisuals = ApplyToVisuals;
        if (ThemeOverlayJson != null) p.ThemeJson = ThemeOverlayJson;

        // Logotipos: se guardan en el perfil y se asocian a la imagen original por nombre y hash perceptual
        p.LogoRules.Clear();
        foreach (var row in ImageRows.Where(r => r.Replace && r.NewImage != null))
        {
            var logo = p.Logos.FirstOrDefault(l => l.Id == row.ProfileLogoId);
            if (logo is null)
            {
                var ext = BrandStudio.Core.ImageEngine.ImageInspector.DetectFormat(row.NewImage!) switch
                {
                    BrandStudio.Core.ImageEngine.ImageFormat.Svg => ".svg",
                    BrandStudio.Core.ImageEngine.ImageFormat.Jpeg => ".jpg",
                    _ => ".png",
                };
                logo = new ProfileLogo { Name = row.NewImageName ?? "Logotipo", Data = row.NewImage, FileName = Guid.NewGuid().ToString("N")[..10] + ext, Usage = p.Logos.Count == 0 ? "Principal" : "Alternativo" };
                p.Logos.Add(logo);
                row.ProfileLogoId = logo.Id;
            }
            p.PrimaryLogoId ??= logo.Id;
            p.LogoRules.Add(new LogoRule
            {
                ResourceName = row.Asset.Name,
                OriginalSha256 = row.Asset.Sha256,
                OriginalPHash = row.Asset.PHash?.ToString("X16"),
                LogoId = logo.Id,
                Placement = row.Placement,
            });
        }
        p.ModifiedAt = DateTimeOffset.Now;
        try
        {
            App.Profiles.Save(p);
            App.Settings.AddRecentProfile(p.Id);
            App.SaveSettings();
            RefreshProfiles();
            _applyingProfile = true;
            SelectedProfile = Profiles.FirstOrDefault(x => x.Id == p.Id);
            _applyingProfile = false;
            App.NotifyDataChanged();
            App.Shell().Notify(existing is null ? $"Perfil «{p.ClientName}» creado." : $"Perfil «{p.ClientName}» actualizado.", ToastKind.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BrandStudio.Core.Common.BrandStudioException)
        {
            Dialogs.Error("No se pudo guardar el perfil", ex.Message);
        }
    }

    private CorporatePalette CurrentPalette()
    {
        var p = new CorporatePalette();
        if (ColorValue.TryParse(PalettePrimary, out var c)) p.Primary = c;
        if (ColorValue.TryParse(PaletteSecondary, out c)) p.Secondary = c;
        if (ColorValue.TryParse(PaletteAccent, out c)) p.Accents = [c];
        if (ColorValue.TryParse(PaletteTertiary, out c)) p.Tertiary = [c];
        if (ColorValue.TryParse(PaletteBackground, out c)) p.Background = c;
        if (ColorValue.TryParse(PaletteSurface, out c)) p.Surface = c;
        if (ColorValue.TryParse(PaletteText, out c)) p.TextPrimary = c;
        if (ColorValue.TryParse(PaletteTextSecondary, out c)) p.TextSecondary = c;
        p.Series = PaletteSeries.Select(s => ColorValue.TryParse(s.Hex, out var x) ? x : (ColorValue?)null).Where(x => x != null).Select(x => x!.Value).ToList();
        return p;
    }

    private void LoadPaletteFrom(CorporatePalette p)
    {
        PalettePrimary = p.Primary.Hex;
        PaletteSecondary = p.Secondary.Hex;
        PaletteTertiary = p.Tertiary.Select(x => x.Hex).FirstOrDefault();
        PaletteAccent = p.Accents.Select(x => x.Hex).FirstOrDefault();
        PaletteBackground = p.Background.Hex;
        PaletteSurface = p.Surface.Hex;
        PaletteText = p.TextPrimary.Hex;
        PaletteTextSecondary = p.TextSecondary.Hex;
        PaletteSeries.Clear();
        foreach (var s in p.EffectiveSeries(8)) PaletteSeries.Add(new EditableColor(s.Hex));
        RefreshVariants();
    }
}

public sealed partial class EditableColor(string hex) : ObservableObject
{
    [ObservableProperty] private string _hex = hex;
}


public sealed record NamingToken(string Token, string Description);
