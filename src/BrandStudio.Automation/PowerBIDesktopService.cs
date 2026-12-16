using System.Diagnostics;
using System.Windows.Automation;
using BrandStudio.Core.Processing;

namespace BrandStudio.Automation;

/// <summary>
/// Automatización local de Power BI Desktop mediante Windows UI Automation (identificadores estables y nombres
/// es/en) y mensajes Win32 para el diálogo común «Guardar como». No usa coordenadas ni pulsaciones de teclado.
/// Las operaciones se serializan: nunca hay dos instancias controladas a la vez.
/// </summary>
public sealed class PowerBIDesktopService : IDesktopService
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private readonly Func<string?> _manualPath;
    public Action<string>? Log { get; set; }

    public PowerBIDesktopService(Func<string?>? manualPath = null) => _manualPath = manualPath ?? (() => null);

    public DesktopInstallation Detect() => DesktopLocator.Detect(_manualPath());

    public void OpenForUser(string path)
    {
        var inst = Detect();
        if (!inst.IsInstalled) throw new BrandStudio.Core.Common.BrandStudioException(BrandStudio.Core.Common.ErrorCode.PowerBINotInstalled, "Power BI Desktop no está instalado.");
        var psi = new ProcessStartInfo(inst.ExecutablePath!) { UseShellExecute = true };
        psi.ArgumentList.Add(path);
        Process.Start(psi);
    }

    public Task<DesktopResult> OpenAndValidateAsync(string path, TimeSpan timeout, Func<InterventionRequest, Task<bool>>? onIntervention, CancellationToken ct) =>
        RunAsync(path, timeout, onIntervention, ct, async (s, sw) =>
        {
            var state = await WaitOpenedAsync(s, timeout, onIntervention, ct);
            return state;
        });

    public Task<DesktopResult> OpenAndSaveAsync(string pbixPath, TimeSpan timeout, Func<InterventionRequest, Task<bool>>? onIntervention, CancellationToken ct) =>
        RunAsync(pbixPath, timeout, onIntervention, ct, async (s, sw) =>
        {
            var opened = await WaitOpenedAsync(s, timeout, onIntervention, ct);
            if (opened.Outcome != DesktopOutcome.Opened) return opened;
            var before = File.GetLastWriteTimeUtc(pbixPath);
            var saveBtn = s.FindById(DesktopUiStrings.SaveButtonId, s.MainWindow());
            if (saveBtn is null || !DesktopSession.Activate(saveBtn))
                return new DesktopResult(DesktopOutcome.Error, "No se encontró el botón Guardar de Power BI Desktop (versión de interfaz no compatible). Utilice el modo asistido.", sw.Elapsed);
            Trace("Guardar invocado");
            return await WaitFileWrittenAsync(s, pbixPath, before, timeout, onIntervention, ct, sw);
        });

    public Task<DesktopResult> SaveProjectAsPbixAsync(string pbipPath, string targetPbix, TimeSpan timeout, Func<InterventionRequest, Task<bool>>? onIntervention, CancellationToken ct) =>
        RunAsync(pbipPath, timeout, onIntervention, ct, async (s, sw) =>
        {
            var opened = await WaitOpenedAsync(s, timeout, onIntervention, ct);
            if (opened.Outcome != DesktopOutcome.Opened) return opened;
            if (File.Exists(targetPbix)) File.Delete(targetPbix);
            var main = s.MainWindow();
            var fileTab = s.FindById(DesktopUiStrings.FileTabId, main);
            if (fileTab is null || !DesktopSession.Activate(fileTab))
                return new DesktopResult(DesktopOutcome.Error, "No se encontró el menú Archivo de Power BI Desktop. Utilice el modo asistido.", sw.Elapsed);
            AutomationElement? saveAs = null;
            for (var i = 0; i < 20 && saveAs is null; i++) { await Task.Delay(500, ct); saveAs = s.FindByName(DesktopUiStrings.SaveAsTab, null, s.MainWindow()); }
            if (saveAs is null || !DesktopSession.Activate(saveAs))
                return new DesktopResult(DesktopOutcome.Error, "No se encontró la opción «Guardar como». Utilice el modo asistido.", sw.Elapsed);
            AutomationElement? browse = null;
            for (var i = 0; i < 20 && browse is null; i++) { await Task.Delay(500, ct); browse = s.FindByName(DesktopUiStrings.BrowseThisDevice, null, s.MainWindow()); }
            if (browse is null || !DesktopSession.Activate(browse))
                return new DesktopResult(DesktopOutcome.Error, "No se encontró «Examinar este dispositivo». Utilice el modo asistido.", sw.Elapsed);
            Trace("Diálogo Guardar como solicitado");
            IntPtr dlg = IntPtr.Zero;
            for (var i = 0; i < 40 && dlg == IntPtr.Zero; i++) { await Task.Delay(500, ct); dlg = FindCommonDialog(s); }
            if (dlg == IntPtr.Zero) return new DesktopResult(DesktopOutcome.Error, "No apareció el cuadro de diálogo «Guardar como».", sw.Elapsed);
            var fill = FillSaveDialog(dlg, targetPbix);
            if (fill != null) return new DesktopResult(DesktopOutcome.Error, fill, sw.Elapsed);
            Trace("Guardar como PBIX confirmado");
            return await WaitFileWrittenAsync(s, targetPbix, DateTime.MinValue, timeout, onIntervention, ct, sw);
        });

    private async Task<DesktopResult> RunAsync(string path, TimeSpan timeout, Func<InterventionRequest, Task<bool>>? onIntervention, CancellationToken ct,
        Func<DesktopSession, Stopwatch, Task<DesktopResult>> body)
    {
        var inst = Detect();
        if (!inst.IsInstalled) return new DesktopResult(DesktopOutcome.NotAvailable, "Power BI Desktop no está instalado.", TimeSpan.Zero);
        await Gate.WaitAsync(ct);
        var sw = Stopwatch.StartNew();
        using var session = new DesktopSession(inst.ExecutablePath!, Path.GetFullPath(path));
        try
        {
            return await Task.Run(async () =>
            {
                session.Start();
                return await body(session, sw);
            }, ct);
        }
        catch (OperationCanceledException)
        {
            return new DesktopResult(DesktopOutcome.Cancelled, "Operación cancelada.", sw.Elapsed);
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
        {
            return new DesktopResult(DesktopOutcome.Error, "Error de automatización: " + ex.Message, sw.Elapsed);
        }
        finally
        {
            await session.CloseAsync();
            foreach (var l in session.Log) Trace(l);
            Gate.Release();
        }
    }

    private void Trace(string message) => Log?.Invoke(message);

    /// <summary>Espera a que el informe esté abierto, detectando errores y diálogos que requieren intervención.</summary>
    private async Task<DesktopResult> WaitOpenedAsync(DesktopSession s, TimeSpan timeout, Func<InterventionRequest, Task<bool>>? onIntervention, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var deadline = timeout;
        while (sw.Elapsed < deadline)
        {
            await Task.Delay(2500, ct);
            if (!s.TryAttach()) continue;
            if (s.HasExited) return new DesktopResult(DesktopOutcome.OpenFailed, "Power BI Desktop se cerró inesperadamente al abrir el archivo.", sw.Elapsed);
            var intervention = await CheckDialogsAsync(s, onIntervention, ct);
            if (intervention is { } r) return r with { Duration = sw.Elapsed };
            if (s.FindByName(DesktopUiStrings.OpenErrorDialogs) != null)
                return new DesktopResult(DesktopOutcome.OpenFailed, "Power BI Desktop no puede abrir el documento (lo considera dañado o no compatible).", sw.Elapsed);
            if (s.MainWindow() != null)
            {
                // Margen para la carga del lienzo y comprobación final de errores tardíos
                await Task.Delay(12000, ct);
                if (s.FindByName(DesktopUiStrings.OpenErrorDialogs) != null)
                    return new DesktopResult(DesktopOutcome.OpenFailed, "Power BI Desktop no puede abrir el documento (lo considera dañado o no compatible).", sw.Elapsed);
                if (await CheckDialogsAsync(s, onIntervention, ct) is { } r2) return r2 with { Duration = sw.Elapsed };
                return new DesktopResult(DesktopOutcome.Opened, $"Power BI Desktop abrió el informe sin errores ({sw.Elapsed.TotalSeconds:0} s).", sw.Elapsed);
            }
        }
        return new DesktopResult(DesktopOutcome.Timeout, $"Power BI Desktop no terminó de abrir el informe en {timeout.TotalMinutes:0} min.", sw.Elapsed);
    }

    /// <summary>Detecta diálogos de etiqueta de confidencialidad o credenciales y pausa a la espera del usuario.</summary>
    private async Task<DesktopResult?> CheckDialogsAsync(DesktopSession s, Func<InterventionRequest, Task<bool>>? onIntervention, CancellationToken ct)
    {
        foreach (var (el, title, _) in s.Dialogs())
        {
            InterventionRequest? req = null;
            var name = title;
            // Algunos diálogos (p. ej. la etiqueta de confidencialidad) son ventanas web sin título: se busca su encabezado dentro
            if (!DesktopUiStrings.Matches(name, DesktopUiStrings.SensitivityLabelDialogs) && s.FindByName(DesktopUiStrings.SensitivityLabelDialogs, null, el) is { } inner)
                name = DesktopSession.NameOf(inner);
            if (DesktopUiStrings.Matches(name, DesktopUiStrings.SensitivityLabelDialogs))
                req = new InterventionRequest("Etiqueta de confidencialidad requerida",
                    "Power BI Desktop solicita elegir una etiqueta de confidencialidad para guardar el informe (directiva de su organización). " +
                    "Seleccione en Power BI Desktop la etiqueta adecuada y pulse «Aplicar»; después pulse «Continuar» en Brand Studio. La aplicación no elige etiquetas en su nombre.", name);
            else if (DesktopUiStrings.Matches(name, DesktopUiStrings.CredentialHints))
                req = new InterventionRequest("Power BI Desktop solicita credenciales",
                    "Power BI Desktop muestra una solicitud de credenciales o de inicio de sesión. Brand Studio no solicita ni almacena credenciales. " +
                    "Complete o cancele la solicitud en Power BI Desktop y pulse «Continuar».", name);
            if (req is null) continue;
            Trace("Intervención requerida: " + name);
            if (onIntervention is null) return new DesktopResult(DesktopOutcome.InterventionRequired, req.Instructions, TimeSpan.Zero);
            var proceed = await onIntervention(req);
            if (!proceed) return new DesktopResult(DesktopOutcome.Cancelled, "El usuario canceló la operación en Power BI Desktop.", TimeSpan.Zero);
            await Task.Delay(1500, ct);
        }
        return null;
    }

    private async Task<DesktopResult> WaitFileWrittenAsync(DesktopSession s, string path, DateTime before, TimeSpan timeout, Func<InterventionRequest, Task<bool>>? onIntervention, CancellationToken ct, Stopwatch sw)
    {
        var start = sw.Elapsed;
        long lastSize = -1;
        var lastWrite = DateTime.MinValue;
        var stable = 0;
        while (sw.Elapsed - start < timeout)
        {
            await Task.Delay(2000, ct);
            if (s.HasExited) return new DesktopResult(DesktopOutcome.Error, "Power BI Desktop se cerró antes de terminar de guardar.", sw.Elapsed);
            if (await CheckDialogsAsync(s, onIntervention, ct) is { } r) return r with { Duration = sw.Elapsed };
            var fi = new FileInfo(path);
            if (!fi.Exists || fi.LastWriteTimeUtc <= before || fi.Length == 0) continue;
            // Power BI Desktop mantiene el archivo abierto mientras el documento está cargado: se considera guardado
            // cuando su tamaño y fecha permanecen estables y el archivo es legible como paquete completo.
            if (fi.Length == lastSize && fi.LastWriteTimeUtc == lastWrite && IsCompleteZip(path)) stable++;
            else stable = 0;
            lastSize = fi.Length;
            lastWrite = fi.LastWriteTimeUtc;
            if (stable >= 2) return new DesktopResult(DesktopOutcome.Saved, $"Power BI Desktop guardó el archivo ({fi.Length:N0} bytes, {sw.Elapsed.TotalSeconds:0} s).", sw.Elapsed);
        }
        return new DesktopResult(DesktopOutcome.Timeout, "Power BI Desktop no terminó de guardar en el tiempo previsto.", sw.Elapsed);
    }

    /// <summary>Comprueba que el archivo es un ZIP completo (registro de fin de directorio central legible).</summary>
    private static bool IsCompleteZip(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (fs.Length < 22) return false;
            var tail = (int)Math.Min(fs.Length, 66000);
            fs.Seek(-tail, SeekOrigin.End);
            var buf = new byte[tail];
            fs.ReadExactly(buf);
            for (var i = buf.Length - 22; i >= 0; i--)
                if (buf[i] == 0x50 && buf[i + 1] == 0x4B && buf[i + 2] == 0x05 && buf[i + 3] == 0x06) return true;
            return false;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private static IntPtr FindCommonDialog(DesktopSession s)
    {
        foreach (var (el, _, cls) in s.Dialogs())
            if (cls == "#32770")
                try { return new IntPtr(el.Current.NativeWindowHandle); } catch (ElementNotAvailableException) { }
        return IntPtr.Zero;
    }

    /// <summary>Selecciona el tipo PBIX, escribe la ruta (verificándola) y pulsa Guardar en el diálogo común.</summary>
    private static string? FillSaveDialog(IntPtr dlg, string target)
    {
        var kids = NativeMethods.Children(dlg);
        IntPtr typeCombo = IntPtr.Zero;
        foreach (var c in kids.Where(k => NativeMethods.ClassOf(k) == "ComboBox" && NativeMethods.GetDlgCtrlID(k) == 0))
            if (!NativeMethods.Children(c).Any(x => NativeMethods.ClassOf(x) == "Edit")) typeCombo = c;
        if (typeCombo != IntPtr.Zero)
        {
            var items = NativeMethods.ComboItems(typeCombo);
            var idx = items.FindIndex(i => i.Contains("*.pbix", StringComparison.OrdinalIgnoreCase));
            if (idx < 0) idx = items.FindIndex(i => i.Contains("pbix", StringComparison.OrdinalIgnoreCase) && !i.Contains("pbit", StringComparison.OrdinalIgnoreCase));
            if (idx < 0) return "El diálogo «Guardar como» no ofrece el tipo PBIX.";
            NativeMethods.SendMessage(typeCombo, NativeMethods.CB_SETCURSEL, idx, IntPtr.Zero);
            var parent = NativeMethods.GetParent(typeCombo);
            var id = NativeMethods.GetDlgCtrlID(typeCombo);
            foreach (var code in new[] { NativeMethods.CBN_SELENDOK, NativeMethods.CBN_SELCHANGE })
                NativeMethods.SendMessage(parent, NativeMethods.WM_COMMAND, (code << 16) | (id & 0xFFFF), typeCombo);
            Thread.Sleep(800);
        }
        var edit = kids.FirstOrDefault(k => NativeMethods.ClassOf(k) == "Edit" && NativeMethods.GetDlgCtrlID(k) == 1001);
        if (edit == IntPtr.Zero) return "No se encontró el campo de nombre de archivo.";
        for (var attempt = 0; attempt < 3; attempt++)
        {
            NativeMethods.SendMessageString(edit, NativeMethods.WM_SETTEXT, IntPtr.Zero, target);
            Thread.Sleep(400);
            if (string.Equals(NativeMethods.GetText(edit), target, StringComparison.OrdinalIgnoreCase)) break;
            if (attempt == 2) return "No se pudo establecer el nombre del archivo de destino.";
        }
        var save = kids.FirstOrDefault(k => NativeMethods.ClassOf(k) == "Button" && NativeMethods.GetDlgCtrlID(k) == 1);
        if (save == IntPtr.Zero) return "No se encontró el botón Guardar del diálogo.";
        NativeMethods.SendMessage(save, NativeMethods.BM_CLICK, IntPtr.Zero, IntPtr.Zero);
        return null;
    }
}

/// <summary>
/// Modo asistido: abre el archivo en Power BI Desktop para que el usuario complete la operación manualmente
/// (p. ej. «Guardar como» PBIX) y espera a que aparezca el archivo esperado.
/// </summary>
public static class AssistedMode
{
    public static async Task<bool> WaitForFileAsync(string expectedPath, TimeSpan timeout, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        long last = -1;
        while (sw.Elapsed < timeout)
        {
            await Task.Delay(2000, ct);
            var fi = new FileInfo(expectedPath);
            if (!fi.Exists) continue;
            if (fi.Length == last && fi.Length > 0)
            {
                try { using var _ = File.Open(expectedPath, FileMode.Open, FileAccess.Read, FileShare.None); return true; }
                catch (IOException) { }
            }
            last = fi.Length;
        }
        return false;
    }
}
