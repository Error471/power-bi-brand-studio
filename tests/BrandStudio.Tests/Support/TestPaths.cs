namespace BrandStudio.Tests.Support;

/// <summary>Rutas de pruebas relativas a la raíz del repositorio (localizada ascendiendo desde el directorio de salida).</summary>
public static class TestPaths
{
    public static string RepoRoot { get; } = FindRoot();

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "PowerBIBrandStudio.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("No se encontró la raíz del repositorio.");
    }

    /// <summary>
    /// Informe de ejemplo: el indicado en la variable BRANDSTUDIO_SAMPLE o, en su defecto, samples/Informe_Ejemplo.pbix
    /// del repositorio. Solo se lee; las pruebas trabajan siempre sobre copias.
    /// </summary>
    public static string SamplePbix { get; } = ResolveSample();

    private static string ResolveSample()
    {
        var env = Environment.GetEnvironmentVariable("BRANDSTUDIO_SAMPLE");
        if (!string.IsNullOrWhiteSpace(env) && File.Exists(env)) return env;
        return Path.Combine(RepoRoot, "samples", "Informe_Ejemplo.pbix");
    }

    public static bool HasSample => File.Exists(SamplePbix);

    /// <summary>Raíz común de las carpetas temporales de las pruebas.</summary>
    public static string TempRoot => Path.Combine(Path.GetTempPath(), "BrandStudioTests");

    /// <summary>Crea una carpeta temporal aislada para la prueba.</summary>
    public static string NewTempDir(string prefix = "t")
    {
        var d = Path.Combine(TempRoot, prefix + "_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(d);
        return d;
    }

    /// <summary>Copia de trabajo del informe de ejemplo (nunca se usa el original).</summary>
    public static string CopySample(string dir, string? name = null)
    {
        var dst = Path.Combine(dir, name ?? "Informe Ejemplo copia.pbix");
        File.Copy(SamplePbix, dst);
        File.SetAttributes(dst, FileAttributes.Normal);
        return dst;
    }
}

/// <summary>Carpeta temporal que se elimina al finalizar la prueba.</summary>
public sealed class TempDir : IDisposable
{
    public string Path { get; }

    public TempDir(string prefix = "t") => Path = TestPaths.NewTempDir(prefix);

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public string Sub(string name)
    {
        var p = System.IO.Path.Combine(Path, name);
        Directory.CreateDirectory(p);
        return p;
    }

    public void Dispose()
    {
        for (var i = 0; i < 5; i++)
        {
            try
            {
                if (Directory.Exists(Path))
                {
                    foreach (var f in Directory.EnumerateFiles(Path, "*", SearchOption.AllDirectories))
                        System.IO.File.SetAttributes(f, FileAttributes.Normal);
                    Directory.Delete(Path, true);
                }
                return;
            }
            catch (IOException) { Thread.Sleep(50); }
            catch (UnauthorizedAccessException) { Thread.Sleep(50); }
        }
    }
}
