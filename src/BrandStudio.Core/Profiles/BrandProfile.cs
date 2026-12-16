using System.Text.Json.Serialization;
using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.ImageEngine;
using BrandStudio.Core.PowerBI;
using BrandStudio.Core.Processing;
using BrandStudio.Core.TextEngine;

namespace BrandStudio.Core.Profiles;

/// <summary>Logotipo almacenado en el perfil (archivo dentro de la carpeta logos/ del perfil).</summary>
public sealed class ProfileLogo
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string Name { get; set; } = "";
    /// <summary>Nombre de archivo relativo dentro de logos/ (nunca una ruta absoluta).</summary>
    public string FileName { get; set; } = "";
    public string Usage { get; set; } = "Principal";
    [JsonIgnore] public byte[]? Data { get; set; }
}

/// <summary>Regla persistente de sustitución de imágenes: qué recursos del informe se sustituyen por qué logotipo del perfil.</summary>
public sealed class LogoRule
{
    /// <summary>Nombre exacto del recurso del informe (opcional).</summary>
    public string? ResourceName { get; set; }
    /// <summary>Hash perceptual del logotipo original a sustituir (opcional, permite reconocerlo en otros informes).</summary>
    public string? OriginalPHash { get; set; }
    public string? OriginalSha256 { get; set; }
    public string LogoId { get; set; } = "";
    public LogoPlacementOptions Placement { get; set; } = new();
}

/// <summary>Excepciones del cliente expresadas de forma independiente de un informe concreto.</summary>
public sealed class ProfileExceptions
{
    public List<string> ExcludedPageNames { get; set; } = [];
    public List<string> ExcludedVisualTypes { get; set; } = [];
    public List<VisualCategory> ExcludedCategories { get; set; } = [];
    public List<FormatPart> ExcludedParts { get; set; } = [];
    public List<string> ExcludedProperties { get; set; } = [];
    public bool IncludeHiddenPages { get; set; } = true;
}

public sealed class GenerationPreferences
{
    public string NamingPattern { get; set; } = OutputNaming.DefaultPattern;
    public ValidationLevel ValidationLevel { get; set; } = ValidationLevel.OpenAndSaveInDesktop;
    public bool ApplyColorsToTheme { get; set; } = true;
    public bool ApplyColorsToVisuals { get; set; } = true;
    public bool ReplaceHighConfidenceLogos { get; set; }
}

/// <summary>Perfil corporativo de cliente (formato versionado; véase docs/PROFILE_FORMAT.md).</summary>
public sealed class BrandProfile
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string ClientName { get; set; } = "";
    public string CommercialName { get; set; } = "";
    public string Notes { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    public DateTimeOffset ModifiedAt { get; set; } = DateTimeOffset.Now;

    public List<ProfileLogo> Logos { get; set; } = [];
    public string? PrimaryLogoId { get; set; }
    public CorporatePalette Palette { get; set; } = new();
    public ColorMethod ColorMethod { get; set; } = ColorMethod.Direct;
    public List<ColorMapping> ColorMappings { get; set; } = [];
    public List<string> ProtectedColors { get; set; } = [];
    public bool ProtectSemanticColors { get; set; } = true;
    public bool ProtectConditionalFormatting { get; set; } = true;
    public List<TextRule> TextRules { get; set; } = [];
    public bool IncludePageNamesInText { get; set; }
    public List<LogoRule> LogoRules { get; set; } = [];
    public ProfileExceptions Exceptions { get; set; } = new();
    public string? ThemeJson { get; set; }
    public GenerationPreferences Generation { get; set; } = new();

    [JsonIgnore] public string DisplayName => string.IsNullOrWhiteSpace(CommercialName) ? ClientName : CommercialName;
    [JsonIgnore] public ProfileLogo? PrimaryLogo => Logos.FirstOrDefault(l => l.Id == PrimaryLogoId) ?? Logos.FirstOrDefault();

    public BrandProfile Duplicate(string newName)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(this, ProfileJson.Options);
        var copy = System.Text.Json.JsonSerializer.Deserialize<BrandProfile>(json, ProfileJson.Options)!;
        copy.Id = Guid.NewGuid().ToString("N");
        copy.ClientName = newName;
        copy.CommercialName = newName;
        copy.CreatedAt = copy.ModifiedAt = DateTimeOffset.Now;
        for (var i = 0; i < Logos.Count; i++) copy.Logos[i].Data = Logos[i].Data;
        return copy;
    }

    /// <summary>
    /// Construye la configuración de personalización para un informe analizado a partir del perfil.
    /// Las excepciones por nombre se traducen a los identificadores internos del informe.
    /// </summary>
    public BrandingConfiguration ToConfiguration(ReportAnalysis analysis)
    {
        var cfg = new BrandingConfiguration
        {
            Method = ColorMethod,
            ProtectSemanticColors = ProtectSemanticColors,
            ProtectConditionalFormatting = ProtectConditionalFormatting,
            ApplyColorsToTheme = Generation.ApplyColorsToTheme,
            ApplyColorsToVisuals = Generation.ApplyColorsToVisuals,
            IncludePageNamesInText = IncludePageNamesInText,
            ThemeOverlayJson = ThemeJson,
        };
        foreach (var c in ProtectedColors) if (ColorValue.TryParse(c, out var cv)) cfg.ProtectedColors.Add(cv.Hex);
        if (ColorMethod == ColorMethod.Direct || ColorMappings.Count > 0)
            cfg.ColorMappings.AddRange(ColorMappings.Select(m => new ColorMapping { Source = m.Source, Target = m.Target, Enabled = m.Enabled, Note = m.Note }));
        if (ColorMethod != ColorMethod.Direct)
        {
            var existing = cfg.ColorMappings.Select(m => ColorValue.TryParse(m.Source, out var s) ? s.Hex : "").ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var s in PaletteTools.SuggestMapping(analysis.Inventory, Palette))
                if (!existing.Contains(s.Source.Hex))
                    cfg.ColorMappings.Add(new ColorMapping { Source = s.Source.Hex, Target = s.Target.Hex, Note = s.Reason });
        }
        cfg.TextRules.AddRange(TextRules.Select(r => new TextRule { Find = r.Find, Replace = r.Replace, MatchCase = r.MatchCase, WholeWord = r.WholeWord, ExactMatch = r.ExactMatch, Enabled = r.Enabled }));

        var scope = cfg.Scope;
        scope.IncludeHiddenPages = Exceptions.IncludeHiddenPages;
        foreach (var p in analysis.Document.Pages)
            if (Exceptions.ExcludedPageNames.Any(n => string.Equals(n.Trim(), p.DisplayName.Trim(), StringComparison.OrdinalIgnoreCase))) scope.ExcludedPages.Add(p.Id);
        foreach (var t in Exceptions.ExcludedVisualTypes) scope.ExcludedVisualTypes.Add(t);
        foreach (var c in Exceptions.ExcludedCategories) scope.ExcludedCategories.Add(c);
        foreach (var p in Exceptions.ExcludedParts) scope.ExcludedParts.Add(p);
        foreach (var p in Exceptions.ExcludedProperties) scope.ExcludedProperties.Add(p);

        // Imágenes: reglas explícitas (nombre o hash) y, opcionalmente, logotipos con confianza alta
        foreach (var asset in analysis.Images)
        {
            var rule = LogoRules.FirstOrDefault(r => Matches(r, asset));
            ProfileLogo? logo = rule != null ? Logos.FirstOrDefault(l => l.Id == rule.LogoId) : null;
            if (logo is null && Generation.ReplaceHighConfidenceLogos && asset.LogoConfidence >= 0.7) logo = PrimaryLogo;
            if (logo?.Data is null) continue;
            cfg.Images.Add(new ImageReplacement
            {
                ResourceName = asset.Name, NewImage = logo.Data, NewImageFileName = logo.FileName, ProfileLogoId = logo.Id,
                Placement = rule?.Placement ?? new LogoPlacementOptions(),
            });
        }
        return cfg;
    }

    private static bool Matches(LogoRule r, ImageAsset a)
    {
        if (r.ResourceName != null && string.Equals(r.ResourceName, a.Name, StringComparison.OrdinalIgnoreCase)) return true;
        if (r.OriginalSha256 != null && string.Equals(r.OriginalSha256, a.Sha256, StringComparison.OrdinalIgnoreCase)) return true;
        if (r.OriginalPHash != null && a.PHash is { } ph && ulong.TryParse(r.OriginalPHash, System.Globalization.NumberStyles.HexNumber, null, out var rh))
            return PerceptualHash.Distance(ph, rh) <= 6;
        return false;
    }
}
