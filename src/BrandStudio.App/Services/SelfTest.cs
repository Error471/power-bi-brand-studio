using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Media.Imaging;
using BrandStudio.Core.ColorEngine;
using BrandStudio.Infrastructure;

namespace BrandStudio.App.Services;

/// <summary>
/// Autodiagnóstico sin interfaz (<c>PowerBIBrandStudio.exe --self-test &lt;resultado.json&gt;</c>), usado por publish.ps1 para
/// validar el ejecutable autocontenido: recursos WPF incrustados, icono, extracción de bibliotecas nativas (SQLite),
/// renderizado SVG y motor de colores. Usa una carpeta de datos temporal y no abre ventanas ni accede a la red.
/// </summary>
public static class SelfTest
{
    public static int Run(Application app, string outputPath)
    {
        var results = new List<object>();
        var ok = true;
        void Check(string name, Func<string> body)
        {
            try { results.Add(new { name, ok = true, detail = body() }); }
            catch (Exception ex) { ok = false; results.Add(new { name, ok = false, detail = ex.GetType().Name + ": " + ex.Message }); }
        }
        var data = Path.Combine(Path.GetTempPath(), "PowerBIBrandStudio.selftest." + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Check("Recursos WPF (tema y estilos)", () =>
            {
                var d = new ResourceDictionary { Source = new Uri("pack://application:,,,/PowerBIBrandStudio;component/Theme/Controls.xaml") };
                return $"{d.Count} recursos";
            });
            Check("Icono incrustado", () =>
            {
                var s = Application.GetResourceStream(new Uri("pack://application:,,,/PowerBIBrandStudio;component/Assets/application.ico"))
                    ?? throw new FileNotFoundException("application.ico");
                var dec = new IconBitmapDecoder(s.Stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                return string.Join(", ", dec.Frames.Select(f => f.PixelWidth).Distinct().OrderBy(x => x)) + " px";
            });
            Check("Almacenamiento local y SQLite (biblioteca nativa)", () =>
            {
                var paths = AppPaths.Resolve(data);
                var h = new HistoryStore(paths);
                return $"{h.Query().Count} registros en {Path.GetFileName(paths.Root)}";
            });
            Check("Renderizado SVG local", () =>
            {
                var svg = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"20\" height=\"10\"><rect width=\"20\" height=\"10\" fill=\"#EAB308\"/></svg>");
                var b = Previews.Thumbnail(svg, 40) ?? throw new InvalidDataException("sin imagen");
                return $"{b.PixelWidth}×{b.PixelHeight}";
            });
            Check("Motor de color (OKLab, WCAG)", () =>
            {
                var r = ColorMath.ContrastRatio(ColorValue.Parse("#000000"), ColorValue.Parse("#FFFFFF"));
                if (Math.Abs(r - 21) > 0.01) throw new InvalidOperationException($"ratio {r}");
                return "21:1";
            });
            Check("Versión", () => typeof(SelfTest).Assembly.GetName().Version?.ToString() ?? "?");
        }
        finally
        {
            try { if (Directory.Exists(data)) Directory.Delete(data, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        var json = JsonSerializer.Serialize(new { ok, results }, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(outputPath, json, new UTF8Encoding(false));
        return ok ? 0 : 1;
    }
}
