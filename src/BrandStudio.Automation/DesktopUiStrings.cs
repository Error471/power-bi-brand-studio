namespace BrandStudio.Automation;

/// <summary>
/// Adaptadores de interfaz de Power BI Desktop (español e inglés). Los identificadores de automatización
/// (AutomationId) son estables entre idiomas; los nombres visibles se comparan con todas las variantes conocidas.
/// </summary>
internal static class DesktopUiStrings
{
    public const string SaveButtonId = "save";
    public const string FileTabId = "Ribbon-file";
    public const string LabelApplyButtonId = "okButton";

    public static readonly string[] OpenErrorDialogs =
    [
        "No se puede abrir el documento", "No se pudo abrir el documento", "No se pudo abrir",
        "Unable to open document", "Couldn't open the document", "Couldn't open", "Cannot open document",
    ];

    public static readonly string[] SensitivityLabelDialogs =
    [
        "Seleccionar una etiqueta de confidencialidad", "Elegir una etiqueta de confidencialidad",
        "Select a sensitivity label", "Choose a sensitivity label", "Apply a sensitivity label",
    ];

    public static readonly string[] CredentialHints =
    [
        "credenciales", "Iniciar sesión", "Acceso a", "Autenticación", "credentials", "Sign in", "Access ", "Authentication",
    ];

    public static readonly string[] DontSave = ["No guardar", "Don't save", "Don't Save", "Do not save"];

    public static readonly string[] SaveAsTab = ["Guardar como", "Save as", "Save As"];

    public static readonly string[] BrowseThisDevice = ["Examinar este dispositivo", "Browse this device", "Examinar", "Browse"];

    public static readonly string[] ReplaceConfirm = ["Sí", "Yes"];

    public static bool Matches(string? name, IEnumerable<string> variants) =>
        !string.IsNullOrEmpty(name) && variants.Any(v => name.Contains(v, StringComparison.OrdinalIgnoreCase));
}
