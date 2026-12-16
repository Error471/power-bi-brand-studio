using System.Diagnostics;
using System.Windows;
using BrandStudio.App.Views;
using Microsoft.Win32;

namespace BrandStudio.App.Services;

/// <summary>Cuadros de diálogo del sistema y mensajes con el estilo de la aplicación.</summary>
public static class Dialogs
{
    public const string ReportFilter = "Informes Power BI (*.pbix;*.pbip)|*.pbix;*.pbip|Archivo PBIX (*.pbix)|*.pbix|Proyecto PBIP (*.pbip)|*.pbip";
    public const string ImageFilter = "Imágenes (*.png;*.jpg;*.jpeg;*.svg;*.bmp;*.webp)|*.png;*.jpg;*.jpeg;*.svg;*.bmp;*.webp";
    public const string ThemeFilter = "Tema de Power BI (*.json)|*.json";
    public const string ProfileFilter = "Perfil de Brand Studio (*.pbbrand)|*.pbbrand";

    private static Window? Owner => Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current?.MainWindow;

    public static string[] OpenFiles(string filter, bool multi = false, string? title = null)
    {
        var d = new OpenFileDialog { Filter = filter, Multiselect = multi, Title = title ?? "Seleccionar archivo", CheckFileExists = true };
        return d.ShowDialog(Owner) == true ? d.FileNames : [];
    }

    public static string? OpenFile(string filter, string? title = null) => OpenFiles(filter, false, title).FirstOrDefault();

    public static string? OpenFolder(string? title = null, string? initial = null)
    {
        var d = new OpenFolderDialog { Title = title ?? "Seleccionar carpeta" };
        if (!string.IsNullOrEmpty(initial) && Directory.Exists(initial)) d.InitialDirectory = initial;
        return d.ShowDialog(Owner) == true ? d.FolderName : null;
    }

    public static string? SaveFile(string filter, string defaultName, string? title = null, string? initialDir = null)
    {
        var d = new SaveFileDialog { Filter = filter, FileName = defaultName, Title = title ?? "Guardar como", OverwritePrompt = true, AddExtension = true };
        if (!string.IsNullOrEmpty(initialDir) && Directory.Exists(initialDir)) d.InitialDirectory = initialDir;
        return d.ShowDialog(Owner) == true ? d.FileName : null;
    }

    public static bool Confirm(string title, string message, string accept = "Aceptar", bool destructive = false) =>
        MessageDialog.Show(Owner, title, message, accept, "Cancelar", destructive ? MessageKind.Danger : MessageKind.Question);

    public static void Info(string title, string message) => MessageDialog.Show(Owner, title, message, "Aceptar", null, MessageKind.Info);

    public static void Error(string title, string message) => MessageDialog.Show(Owner, title, message, "Aceptar", null, MessageKind.Error);

    public static void OpenInExplorer(string path)
    {
        try
        {
            if (File.Exists(path)) Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            else if (Directory.Exists(path)) Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    /// <summary>Abre un archivo local con la aplicación predeterminada (p. ej. informe HTML).</summary>
    public static void OpenWithShell(string path)
    {
        try { if (File.Exists(path)) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { Error("No se puede abrir", ex.Message); }
    }
}
