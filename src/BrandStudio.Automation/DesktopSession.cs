using System.Diagnostics;
using System.Windows.Automation;

namespace BrandStudio.Automation;

/// <summary>
/// Instancia de Power BI Desktop iniciada y controlada por la aplicación. Identifica su proceso comparando
/// los procesos existentes antes del arranque y el título de la ventana, de modo que nunca actúa sobre
/// instancias abiertas previamente por el usuario.
/// </summary>
internal sealed class DesktopSession : IDisposable
{
    private readonly string _exe;
    private readonly string _file;
    private readonly HashSet<int> _preexisting;
    public Process? Process { get; private set; }
    public string BaseName { get; }
    public List<string> Log { get; } = [];

    public DesktopSession(string exe, string file)
    {
        _exe = exe;
        _file = file;
        BaseName = Path.GetFileNameWithoutExtension(file);
        _preexisting = System.Diagnostics.Process.GetProcessesByName("PBIDesktop").Select(p => p.Id).ToHashSet();
    }

    public void Start()
    {
        var psi = new ProcessStartInfo(_exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(_file)! };
        psi.ArgumentList.Add(_file);
        System.Diagnostics.Process.Start(psi);
        Log.Add($"Iniciado Power BI Desktop con {Path.GetFileName(_file)}");
    }

    /// <summary>Busca el proceso propio: nuevo respecto a la instantánea inicial y, si hay varios, el que muestra el archivo.</summary>
    public bool TryAttach()
    {
        if (Process is { HasExited: false }) return true;
        var fresh = System.Diagnostics.Process.GetProcessesByName("PBIDesktop").Where(p => !_preexisting.Contains(p.Id)).ToList();
        if (fresh.Count == 0) return false;
        Process = fresh.Count == 1 ? fresh[0] : fresh.FirstOrDefault(p => SafeTitle(p).Contains(BaseName, StringComparison.OrdinalIgnoreCase)) ?? fresh.OrderBy(p => SafeStart(p)).First();
        Log.Add($"Proceso controlado: PID {Process.Id}");
        return true;
    }

    private static string SafeTitle(Process p) { try { return p.MainWindowTitle; } catch (InvalidOperationException) { return ""; } }
    private static DateTime SafeStart(Process p) { try { return p.StartTime; } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { return DateTime.MaxValue; } }

    public bool HasExited => Process is null || Process.HasExited;

    /// <summary>Ventanas de nivel superior del proceso controlado.</summary>
    public List<AutomationElement> Windows()
    {
        if (Process is null || Process.HasExited) return [];
        try
        {
            var cond = new PropertyCondition(AutomationElement.ProcessIdProperty, Process.Id);
            return AutomationElement.RootElement.FindAll(TreeScope.Children, cond).Cast<AutomationElement>().ToList();
        }
        catch (ElementNotAvailableException) { return []; }
    }

    public static string NameOf(AutomationElement e)
    {
        try { return e.Current.Name ?? ""; }
        catch (ElementNotAvailableException) { return ""; }
    }

    public AutomationElement? MainWindow() =>
        Windows().FirstOrDefault(w => NameOf(w).Contains(BaseName, StringComparison.OrdinalIgnoreCase));

    /// <summary>Busca un descendiente por nombre (cualquiera de las variantes) en las ventanas del proceso.</summary>
    public AutomationElement? FindByName(IEnumerable<string> names, ControlType? type = null, AutomationElement? scope = null)
    {
        foreach (var root in scope != null ? [scope] : Windows())
        {
            foreach (var n in names)
            {
                Condition c = new PropertyCondition(AutomationElement.NameProperty, n, PropertyConditionFlags.IgnoreCase);
                if (type != null) c = new AndCondition(c, new PropertyCondition(AutomationElement.ControlTypeProperty, type));
                try
                {
                    var found = NameOf(root).Equals(n, StringComparison.OrdinalIgnoreCase) && type is null ? root : root.FindFirst(TreeScope.Descendants, c);
                    if (found != null) return found;
                }
                catch (ElementNotAvailableException) { }
            }
        }
        return null;
    }

    public AutomationElement? FindById(string automationId, AutomationElement? scope = null)
    {
        foreach (var root in scope != null ? [scope] : Windows())
        {
            try
            {
                var found = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, automationId));
                if (found != null) return found;
            }
            catch (ElementNotAvailableException) { }
        }
        return null;
    }

    /// <summary>Activa un control mediante el patrón disponible (Invoke, SelectionItem, Toggle o ExpandCollapse).</summary>
    public static bool Activate(AutomationElement e)
    {
        try
        {
            if (e.TryGetCurrentPattern(InvokePattern.Pattern, out var ip)) { ((InvokePattern)ip).Invoke(); return true; }
            if (e.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var sp)) { ((SelectionItemPattern)sp).Select(); return true; }
            if (e.TryGetCurrentPattern(TogglePattern.Pattern, out var tp)) { ((TogglePattern)tp).Toggle(); return true; }
            if (e.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var ep)) { ((ExpandCollapsePattern)ep).Expand(); return true; }
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException) { }
        return false;
    }

    /// <summary>Nombres de las ventanas secundarias (diálogos) del proceso.</summary>
    public List<(AutomationElement Element, string Name, string Class)> Dialogs()
    {
        var main = MainWindow();
        var result = new List<(AutomationElement, string, string)>();
        foreach (var w in Windows())
        {
            if (main != null && System.Windows.Automation.Automation.Compare(w, main)) continue;
            string cls;
            try { cls = w.Current.ClassName ?? ""; } catch (ElementNotAvailableException) { continue; }
            result.Add((w, NameOf(w), cls));
            // Diálogos modales dentro de la ventana principal (ventanas hijas)
        }
        if (main != null)
        {
            try
            {
                foreach (AutomationElement child in main.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Window)))
                    result.Add((child, NameOf(child), child.Current.ClassName ?? ""));
            }
            catch (ElementNotAvailableException) { }
        }
        return result;
    }

    /// <summary>Cierra la instancia controlada sin guardar. Solo como último recurso termina el proceso propio.</summary>
    public async Task CloseAsync()
    {
        var p = Process;
        if (p is null || p.HasExited) return;
        for (var attempt = 0; attempt < 4 && !p.HasExited; attempt++)
        {
            try
            {
                // Diálogo de error abierto: se descarta con su botón de cierre/aceptar
                foreach (var (el, name, _) in Dialogs())
                {
                    var dont = FindByName(DesktopUiStrings.DontSave, ControlType.Button, el);
                    if (dont != null) { Activate(dont); Log.Add("Cerrado sin guardar (No guardar)."); }
                    else if (DesktopUiStrings.Matches(name, DesktopUiStrings.OpenErrorDialogs))
                    {
                        var close = el.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
                        if (close != null) Activate(close);
                    }
                }
                var main = MainWindow();
                if (main != null && main.TryGetCurrentPattern(WindowPattern.Pattern, out var wp)) ((WindowPattern)wp).Close();
                else p.CloseMainWindow();
            }
            catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException) { }
            for (var i = 0; i < 12 && !p.HasExited; i++)
            {
                await Task.Delay(1000);
                var dont = FindByName(DesktopUiStrings.DontSave, ControlType.Button);
                if (dont != null) { Activate(dont); Log.Add("Cerrado sin guardar (No guardar)."); }
            }
        }
        if (!p.HasExited)
        {
            // Proceso iniciado por la aplicación que no responde: se termina para liberar los archivos de trabajo
            try { p.Kill(entireProcessTree: true); Log.Add("La instancia controlada no respondía y se ha terminado."); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
    }

    public void Dispose() => Process?.Dispose();
}
