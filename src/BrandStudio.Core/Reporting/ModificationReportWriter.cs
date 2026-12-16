using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.Processing;
using BrandStudio.Core.Validation;

namespace BrandStudio.Core.Reporting;

public enum ReportFormatKind { Html, Json, Csv, Txt }

/// <summary>
/// Informe de modificaciones de un trabajo. Solo contiene metadatos de formato (colores, nombres de recursos,
/// textos estáticos del lienzo y resultados de validación); nunca datos del modelo, registros ni credenciales.
/// </summary>
public static class ModificationReportWriter
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    public static string Extension(ReportFormatKind f) => f switch
    {
        ReportFormatKind.Html => ".html",
        ReportFormatKind.Json => ".json",
        ReportFormatKind.Csv => ".csv",
        _ => ".txt",
    };

    public static void Write(JobResult r, string path, ReportFormatKind format)
    {
        var content = format switch
        {
            ReportFormatKind.Html => ToHtml(r),
            ReportFormatKind.Json => ToJson(r),
            ReportFormatKind.Csv => ToCsv(r),
            _ => ToText(r),
        };
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, content, new UTF8Encoding(format == ReportFormatKind.Csv));
    }

    private sealed record Summary(string Label, string Value);

    private static List<Summary> Summarize(JobResult r)
    {
        var plan = r.Plan;
        var ops = plan?.ToApply.ToList() ?? [];
        return
        [
            new("Fecha y hora", r.StartedAt.ToString("dd/MM/yyyy HH:mm:ss", Es)),
            new("Informe original", Path.GetFileName(r.Job.SourcePath)),
            new("Informe generado", r.OutputPath != null ? Path.GetFileName(r.OutputPath) : "—"),
            new("Cliente", Dash(r.Job.ClientName)),
            new("Perfil aplicado", Dash(r.Job.ProfileName)),
            new("Formato de origen", Dash(r.SourceFormat)),
            new("Versión de la aplicación", r.AppVersion),
            new("Versión de Power BI Desktop", r.DesktopVersion ?? "No detectado"),
            new("Duración", $"{r.Duration.TotalSeconds.ToString("0.0", Es)} s"),
            new("Páginas analizadas", r.PagesAnalyzed.ToString(Es)),
            new("Páginas modificadas", (plan?.AffectedPages.Count ?? 0).ToString(Es)),
            new("Visuales analizados", r.VisualsAnalyzed.ToString(Es)),
            new("Visuales modificados", (plan?.AffectedVisuals ?? 0).ToString(Es)),
            new("Colores sustituidos", ops.Count(o => o.Kind is OperationKind.Color or OperationKind.ThemeColor).ToString(Es)),
            new("Imágenes sustituidas", ops.Count(o => o.Kind is OperationKind.Image or OperationKind.ImageResourceCopy).ToString(Es)),
            new("Textos sustituidos", ops.Count(o => o.Kind is OperationKind.Text or OperationKind.PageName).ToString(Es)),
            new("Elementos protegidos", (plan?.ProtectedCount ?? 0).ToString(Es)),
            new("Elementos excluidos", (plan?.ExcludedCount ?? 0).ToString(Es)),
            new("Advertencias", r.Warnings.Count.ToString(Es)),
            new("Errores", r.Errors.Count.ToString(Es)),
            new("Resultado final", r.StatusLabel),
        ];
    }

    private static string Dash(string? s) => string.IsNullOrWhiteSpace(s) ? "—" : s;

    public static string ToJson(JobResult r)
    {
        var root = new JsonObject
        {
            ["schema"] = "powerbi-brand-studio/modification-report",
            ["schemaVersion"] = 1,
            ["summary"] = new JsonObject(Summarize(r).Select(s => KeyValuePair.Create(s.Label, (JsonNode?)JsonValue.Create(s.Value)))),
            ["status"] = r.Status.ToString(),
            ["operations"] = new JsonArray((r.Plan?.Operations ?? []).Select(o => (JsonNode?)new JsonObject
            {
                ["id"] = o.Id,
                ["kind"] = o.Kind.ToString(),
                ["status"] = o.Enabled ? o.Status.ToString() : "Disabled",
                ["location"] = o.Location.Describe(),
                ["pageId"] = o.Location.PageId,
                ["visualId"] = o.Location.VisualId,
                ["property"] = o.Property,
                ["before"] = o.Before,
                ["after"] = o.After,
                ["reason"] = o.Reason,
            }).ToArray()),
            ["validation"] = new JsonArray(r.Checks.Select(c => (JsonNode?)new JsonObject
            {
                ["area"] = c.Area, ["check"] = c.Name, ["status"] = c.Status.ToString(), ["detail"] = c.Detail,
            }).ToArray()),
            ["contrast"] = new JsonArray(r.Contrast.Select(c => (JsonNode?)new JsonObject
            {
                ["location"] = c.Location.Describe(), ["element"] = c.Element, ["foreground"] = c.Foreground?.Hex, ["background"] = c.Background?.Hex,
                ["ratio"] = c.Ratio, ["required"] = c.Required, ["result"] = c.Result.ToString(), ["suggested"] = c.Suggested?.Hex,
            }).ToArray()),
            ["warnings"] = new JsonArray(r.Warnings.Select(w => (JsonNode?)JsonValue.Create(w)).ToArray()),
            ["errors"] = new JsonArray(r.Errors.Select(w => (JsonNode?)JsonValue.Create(w)).ToArray()),
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    public static string ToCsv(JobResult r)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Tipo;Estado;Página;Visual;Propiedad;Antes;Después;Motivo");
        foreach (var o in r.Plan?.Operations ?? [])
            sb.AppendLine(string.Join(';', new[]
            {
                PlannedOperation.KindLabel(o.Kind), o.Enabled ? PlannedOperation.StatusLabel(o.Status) : "Desactivada",
                o.Location.PageName ?? "", o.Location.VisualLabel ?? "", o.Property, o.Before, o.After, o.Reason,
            }.Select(Csv)));
        sb.AppendLine();
        sb.AppendLine("Área;Comprobación;Resultado;Detalle");
        foreach (var c in r.Checks) sb.AppendLine(string.Join(';', new[] { c.Area, c.Name, c.StatusLabel, c.Detail }.Select(Csv)));
        return sb.ToString();
    }

    private static string Csv(string? s)
    {
        s ??= "";
        // Prevención de inyección de fórmulas en hojas de cálculo
        if (s.Length > 0 && "=+-@\t\r".Contains(s[0])) s = "'" + s;
        return s.Contains(';') || s.Contains('"') || s.Contains('\n') ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    }

    public static string ToText(JobResult r)
    {
        var sb = new StringBuilder();
        sb.AppendLine("POWER BI BRAND STUDIO · INFORME DE MODIFICACIONES");
        sb.AppendLine(new string('=', 60));
        foreach (var s in Summarize(r)) sb.AppendLine($"{s.Label,-30} {s.Value}");
        sb.AppendLine();
        sb.AppendLine("VALIDACIÓN");
        sb.AppendLine(new string('-', 60));
        foreach (var c in r.Checks) sb.AppendLine($"[{c.StatusLabel}] {c.Area} · {c.Name}: {c.Detail}");
        sb.AppendLine();
        sb.AppendLine("OPERACIONES");
        sb.AppendLine(new string('-', 60));
        foreach (var o in r.Plan?.Operations ?? [])
            sb.AppendLine($"[{(o.Enabled ? PlannedOperation.StatusLabel(o.Status) : "Desactivada")}] {PlannedOperation.KindLabel(o.Kind)} · {o.Location.Describe()} · {o.Property}: {o.Before} → {o.After}{(o.Reason.Length > 0 ? "  (" + o.Reason + ")" : "")}");
        if (r.Contrast.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("CONTRASTE");
            sb.AppendLine(new string('-', 60));
            foreach (var c in r.Contrast) sb.AppendLine($"[{c.ResultLabel}] {c.Location.Describe()} · {c.Element}: {c.Foreground?.Hex} / {c.Background?.Hex} = {c.Ratio}:1 (mín. {c.Required}:1) {c.Suggested?.Hex}");
        }
        if (r.Warnings.Count > 0) { sb.AppendLine(); sb.AppendLine("ADVERTENCIAS"); foreach (var w in r.Warnings) sb.AppendLine(" · " + w); }
        if (r.Errors.Count > 0) { sb.AppendLine(); sb.AppendLine("ERRORES"); foreach (var w in r.Errors) sb.AppendLine(" · " + w); }
        return sb.ToString();
    }

    public static string ToHtml(JobResult r)
    {
        static string E(string? s) => WebUtility.HtmlEncode(s ?? "");
        static string Swatch(string? v) => ColorValue.TryParse(v ?? "", out var c) ? $"<span class=\"sw\" style=\"background:{c.HexWithAlpha}\"></span>" : "";
        var statusClass = r.Status switch
        {
            JobStatus.Validated => "ok",
            JobStatus.CompletedWithWarnings or JobStatus.PendingManualValidation => "warn",
            _ => "err",
        };
        var sb = new StringBuilder();
        sb.Append("""
<!DOCTYPE html><html lang="es"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Informe de modificaciones · Power BI Brand Studio</title>
<style>
:root{--bg:#F7F8FA;--s:#fff;--t:#1F2937;--t2:#64748B;--b:#E2E8F0;--a:#EAB308;--ok:#16A34A;--err:#DC2626;--warn:#D97706}
*{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--t);font:14px/1.5 "Segoe UI Variable Text","Segoe UI",system-ui,sans-serif}
main{max-width:1180px;margin:0 auto;padding:40px 32px}h1{font-size:26px;font-weight:600;margin:0 0 4px}h2{font-size:17px;font-weight:600;margin:36px 0 12px}
.sub{color:var(--t2);margin:0 0 24px}.card{background:var(--s);border:1px solid var(--b);border-radius:12px;padding:20px;overflow:auto}
.grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(240px,1fr));gap:12px 24px}.k{color:var(--t2);font-size:12px}.v{font-weight:600}
.badge{display:inline-block;padding:3px 10px;border-radius:999px;font-weight:600;font-size:13px}.ok{background:#DCFCE7;color:#166534}.warn{background:#FEF3C7;color:#92400E}.err{background:#FEE2E2;color:#991B1B}.skip{background:#F1F5F9;color:#475569}
table{width:100%;border-collapse:collapse;font-size:13px}th{text-align:left;color:var(--t2);font-weight:600;border-bottom:1px solid var(--b);padding:8px 10px;white-space:nowrap}
td{border-bottom:1px solid #F1F5F9;padding:8px 10px;vertical-align:top}.sw{display:inline-block;width:14px;height:14px;border-radius:4px;border:1px solid rgba(0,0,0,.15);vertical-align:-2px;margin-right:6px}
.mono{font-family:"Cascadia Mono",Consolas,monospace;font-size:12px}ul{margin:0;padding-left:18px}footer{color:var(--t2);font-size:12px;margin-top:40px}
</style></head><body><main>
""");
        sb.Append($"<h1>Informe de modificaciones</h1><p class=\"sub\">{E(Path.GetFileName(r.Job.SourcePath))} → {E(r.OutputPath != null ? Path.GetFileName(r.OutputPath) : "sin resultado")} · <span class=\"badge {statusClass}\">{E(r.StatusLabel)}</span></p>");
        sb.Append("<div class=\"card grid\">");
        foreach (var s in Summarize(r)) sb.Append($"<div><div class=\"k\">{E(s.Label)}</div><div class=\"v\">{E(s.Value)}</div></div>");
        sb.Append("</div>");

        sb.Append("<h2>Validación</h2><div class=\"card\"><table><tr><th>Área</th><th>Comprobación</th><th>Resultado</th><th>Detalle</th></tr>");
        foreach (var c in r.Checks)
        {
            var cls = c.Status switch { CheckStatus.Passed => "ok", CheckStatus.Warning => "warn", CheckStatus.Failed => "err", _ => "skip" };
            sb.Append($"<tr><td>{E(c.Area)}</td><td>{E(c.Name)}</td><td><span class=\"badge {cls}\">{E(c.StatusLabel)}</span></td><td>{E(c.Detail)}</td></tr>");
        }
        sb.Append("</table></div>");

        if (r.Errors.Count + r.Warnings.Count > 0)
        {
            sb.Append("<h2>Advertencias y errores</h2><div class=\"card\"><ul>");
            foreach (var e in r.Errors) sb.Append($"<li><b style=\"color:var(--err)\">Error:</b> {E(e)}</li>");
            foreach (var w in r.Warnings) sb.Append($"<li>{E(w)}</li>");
            sb.Append("</ul></div>");
        }

        var ops = r.Plan?.Operations ?? [];
        sb.Append($"<h2>Operaciones ({ops.Count})</h2><div class=\"card\"><table><tr><th>Tipo</th><th>Estado</th><th>Ubicación</th><th>Propiedad</th><th>Antes</th><th>Después</th><th>Motivo</th></tr>");
        foreach (var o in ops.Take(5000))
        {
            var cls = !o.Enabled ? "skip" : o.Status switch { OperationStatus.Apply => "ok", OperationStatus.Protected => "warn", OperationStatus.Unsupported => "err", _ => "skip" };
            sb.Append($"<tr><td>{E(PlannedOperation.KindLabel(o.Kind))}</td><td><span class=\"badge {cls}\">{E(o.Enabled ? PlannedOperation.StatusLabel(o.Status) : "Desactivada")}</span></td><td>{E(o.Location.Describe())}</td><td class=\"mono\">{E(o.Property)}</td><td>{Swatch(o.Before)}{E(o.Before)}</td><td>{Swatch(o.After)}{E(o.After)}</td><td>{E(o.Reason)}</td></tr>");
        }
        sb.Append("</table></div>");

        if (r.Contrast.Count > 0)
        {
            sb.Append("<h2>Contraste (WCAG 2.2)</h2><div class=\"card\"><table><tr><th>Ubicación</th><th>Elemento</th><th>Primer plano</th><th>Fondo</th><th>Ratio</th><th>Mínimo</th><th>Resultado</th><th>Propuesta</th></tr>");
            foreach (var c in r.Contrast)
                sb.Append($"<tr><td>{E(c.Location.Describe())}</td><td>{E(c.Element)}</td><td>{Swatch(c.Foreground?.Hex)}{E(c.Foreground?.Hex)}</td><td>{Swatch(c.Background?.Hex)}{E(c.Background?.Hex)}</td><td>{c.Ratio?.ToString("0.00", Es)}</td><td>{c.Required.ToString("0.#", Es)}:1</td><td>{E(c.ResultLabel)}</td><td>{Swatch(c.Suggested?.Hex)}{E(c.Suggested?.Hex)}</td></tr>");
            sb.Append("</table></div>");
        }
        sb.Append("<footer>Generado localmente por Power BI Brand Studio. Este informe no contiene datos del modelo, registros de negocio ni credenciales.</footer></main></body></html>");
        return sb.ToString();
    }
}
