using System.Globalization;
using System.Text;
using System.Text.Json;
using BrandStudio.Core.Processing;
using BrandStudio.Core.Reporting;
using Microsoft.Data.Sqlite;

namespace BrandStudio.Infrastructure;

public sealed class HistoryEntry
{
    public long Id { get; set; }
    public string JobId { get; set; } = "";
    public DateTimeOffset Date { get; set; }
    public string Client { get; set; } = "";
    public string ProfileName { get; set; } = "";
    public string SourcePath { get; set; } = "";
    public string? OutputPath { get; set; }
    public double DurationSeconds { get; set; }
    public JobStatus Status { get; set; }
    public int Modifications { get; set; }
    public string Validation { get; set; } = "";
    /// <summary>Carpeta Reports/&lt;jobId&gt; con el informe de modificaciones y la configuración usada.</summary>
    public string? ReportFolder { get; set; }

    public string StatusLabel => JobLabels.Status(Status);
    public string StatusShort => JobLabels.ShortStatus(Status);
    public string SourceName => Path.GetFileName(SourcePath);
    public string OutputName => OutputPath is null ? "—" : Path.GetFileName(OutputPath);
    public string DurationLabel => DurationSeconds < 60 ? $"{DurationSeconds:0} s" : $"{DurationSeconds / 60:0} min {DurationSeconds % 60:0} s";
    public bool OutputExists => OutputPath != null && File.Exists(OutputPath);
    public string? HtmlReport => ReportFolder is null ? null : Path.Combine(ReportFolder, "informe.html");
}

/// <summary>Historial persistente local (SQLite en History/history.db). Eliminar entradas nunca elimina los PBIX generados.</summary>
public sealed class HistoryStore
{
    private readonly string _cs;
    private readonly AppPaths _paths;

    public HistoryStore(AppPaths paths)
    {
        _paths = paths;
        _cs = new SqliteConnectionStringBuilder { DataSource = Path.Combine(paths.History, "history.db"), Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false }.ToString();
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS history(
              id INTEGER PRIMARY KEY AUTOINCREMENT, job_id TEXT NOT NULL, date TEXT NOT NULL, client TEXT, profile TEXT,
              source TEXT NOT NULL, output TEXT, duration REAL, status TEXT NOT NULL, modifications INTEGER, validation TEXT, report_folder TEXT);
            CREATE INDEX IF NOT EXISTS ix_history_date ON history(date);
            PRAGMA user_version = 1;
            """;
        cmd.ExecuteNonQuery();
    }

    private SqliteConnection Open()
    {
        var c = new SqliteConnection(_cs);
        c.Open();
        return c;
    }

    /// <summary>Registra un trabajo y guarda sus informes (HTML/JSON) y la configuración en Reports/&lt;jobId&gt;.</summary>
    public HistoryEntry Record(JobResult r)
    {
        var folder = Path.Combine(_paths.Reports, r.Job.Id);
        Directory.CreateDirectory(folder);
        ModificationReportWriter.Write(r, Path.Combine(folder, "informe.html"), ReportFormatKind.Html);
        ModificationReportWriter.Write(r, Path.Combine(folder, "informe.json"), ReportFormatKind.Json);
        SaveConfiguration(r.Job, folder);
        var e = new HistoryEntry
        {
            JobId = r.Job.Id, Date = r.StartedAt, Client = r.Job.ClientName, ProfileName = r.Job.ProfileName, SourcePath = r.Job.SourcePath,
            OutputPath = r.OutputPath, DurationSeconds = r.Duration.TotalSeconds, Status = r.Status, Modifications = r.ModificationCount,
            Validation = string.Join(" · ", r.Checks.GroupBy(c => c.Status).Select(g => $"{g.Count()} {g.First().StatusLabel.ToLowerInvariant()}")),
            ReportFolder = folder,
        };
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO history(job_id,date,client,profile,source,output,duration,status,modifications,validation,report_folder) VALUES($j,$d,$c,$p,$s,$o,$du,$st,$m,$v,$rf); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("$j", e.JobId);
        cmd.Parameters.AddWithValue("$d", e.Date.ToString("o", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$c", e.Client);
        cmd.Parameters.AddWithValue("$p", e.ProfileName);
        cmd.Parameters.AddWithValue("$s", e.SourcePath);
        cmd.Parameters.AddWithValue("$o", (object?)e.OutputPath ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$du", e.DurationSeconds);
        cmd.Parameters.AddWithValue("$st", e.Status.ToString());
        cmd.Parameters.AddWithValue("$m", e.Modifications);
        cmd.Parameters.AddWithValue("$v", e.Validation);
        cmd.Parameters.AddWithValue("$rf", folder);
        e.Id = (long)cmd.ExecuteScalar()!;
        return e;
    }

    private static void SaveConfiguration(BrandingJob job, string folder)
    {
        var cfg = job.Configuration;
        var assets = Path.Combine(folder, "assets");
        for (var i = 0; i < cfg.Images.Count; i++)
        {
            if (cfg.Images[i].NewImage is not { } data) continue;
            Directory.CreateDirectory(assets);
            File.WriteAllBytes(Path.Combine(assets, $"image{i}.bin"), data);
        }
        var info = new JsonDocumentWrapper(job.SourcePath, job.ClientName, job.ProfileId, job.ProfileName, job.ValidationLevel, cfg);
        File.WriteAllText(Path.Combine(folder, "configuracion.json"), JsonSerializer.Serialize(info, ProfileJson.Options));
    }

    public sealed record JsonDocumentWrapper(string SourcePath, string ClientName, string? ProfileId, string ProfileName, ValidationLevel ValidationLevel, BrandingConfiguration Configuration);

    /// <summary>Recupera la configuración de una operación anterior para repetirla.</summary>
    public static JsonDocumentWrapper? LoadConfiguration(HistoryEntry e)
    {
        if (e.ReportFolder is null) return null;
        var file = Path.Combine(e.ReportFolder, "configuracion.json");
        if (!File.Exists(file)) return null;
        var w = JsonSerializer.Deserialize<JsonDocumentWrapper>(File.ReadAllText(file), ProfileJson.Options);
        if (w is null) return null;
        for (var i = 0; i < w.Configuration.Images.Count; i++)
        {
            var f = Path.Combine(e.ReportFolder, "assets", $"image{i}.bin");
            if (File.Exists(f)) w.Configuration.Images[i].NewImage = File.ReadAllBytes(f);
        }
        return w;
    }

    public List<HistoryEntry> Query(string? search = null, JobStatus? status = null, int limit = 2000)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        var sb = new StringBuilder("SELECT id,job_id,date,client,profile,source,output,duration,status,modifications,validation,report_folder FROM history WHERE 1=1");
        if (!string.IsNullOrWhiteSpace(search))
        {
            sb.Append(" AND (client LIKE $q OR profile LIKE $q OR source LIKE $q OR output LIKE $q)");
            cmd.Parameters.AddWithValue("$q", "%" + search.Trim() + "%");
        }
        if (status != null) { sb.Append(" AND status=$st"); cmd.Parameters.AddWithValue("$st", status.ToString()); }
        sb.Append(" ORDER BY date DESC LIMIT $l");
        cmd.Parameters.AddWithValue("$l", limit);
        cmd.CommandText = sb.ToString();
        var list = new List<HistoryEntry>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            list.Add(new HistoryEntry
            {
                Id = r.GetInt64(0), JobId = r.GetString(1), Date = DateTimeOffset.Parse(r.GetString(2), CultureInfo.InvariantCulture),
                Client = r.IsDBNull(3) ? "" : r.GetString(3), ProfileName = r.IsDBNull(4) ? "" : r.GetString(4), SourcePath = r.GetString(5),
                OutputPath = r.IsDBNull(6) ? null : r.GetString(6), DurationSeconds = r.IsDBNull(7) ? 0 : r.GetDouble(7),
                Status = Enum.TryParse<JobStatus>(r.GetString(8), out var st) ? st : JobStatus.Failed, Modifications = r.IsDBNull(9) ? 0 : r.GetInt32(9),
                Validation = r.IsDBNull(10) ? "" : r.GetString(10), ReportFolder = r.IsDBNull(11) ? null : r.GetString(11),
            });
        return list;
    }

    /// <summary>Elimina una entrada y su carpeta de informe. El PBIX generado no se elimina.</summary>
    public void Delete(long id)
    {
        var e = Query().FirstOrDefault(x => x.Id == id);
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "DELETE FROM history WHERE id=$id";
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
        if (e?.ReportFolder != null && e.ReportFolder.StartsWith(_paths.Reports, StringComparison.OrdinalIgnoreCase)) BrandingPipeline.TryDelete(e.ReportFolder);
    }

    public void Clear()
    {
        foreach (var e in Query()) Delete(e.Id);
    }

    public int PruneOlderThan(int days)
    {
        var cutoff = DateTimeOffset.Now.AddDays(-days);
        var old = Query().Where(e => e.Date < cutoff).ToList();
        foreach (var e in old) Delete(e.Id);
        return old.Count;
    }

    public static void ExportCsv(IEnumerable<HistoryEntry> entries, string path)
    {
        static string Q(string? s)
        {
            s ??= "";
            if (s.Length > 0 && "=+-@".Contains(s[0])) s = "'" + s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }
        var sb = new StringBuilder("Fecha;Cliente;Perfil;Informe original;Informe generado;Duración (s);Estado;Modificaciones;Validación\r\n");
        foreach (var e in entries)
            sb.AppendLine(string.Join(';', Q(e.Date.ToString("yyyy-MM-dd HH:mm:ss")), Q(e.Client), Q(e.ProfileName), Q(e.SourcePath), Q(e.OutputPath),
                e.DurationSeconds.ToString("0.0", CultureInfo.InvariantCulture), Q(e.StatusLabel), e.Modifications, Q(e.Validation)));
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
    }
}
