using System.Text.Json;
using BrandStudio.Core.Processing;
using BrandStudio.Core.Themes;
using BrandStudio.Core.Validation;
using BrandStudio.Infrastructure;
using BrandStudio.Tests.Support;
using Xunit;

namespace BrandStudio.Tests.Unit;

public sealed class AppPathsTests : IDisposable
{
    private readonly TempDir _dir = new("paths");
    public void Dispose() => _dir.Dispose();

    [Fact]
    public void Override_CreatesFullLayout_InLocalMode()
    {
        var root = Path.Combine(_dir.Path, "datos con espacios Ñ");
        var p = AppPaths.Resolve(root);
        Assert.Equal(root, p.Root);
        Assert.False(p.IsPortable);
        foreach (var sub in new[] { "Profiles", "Themes", "Logs", "Temp", "Reports", "Cache", "Config", "History" })
            Assert.True(Directory.Exists(Path.Combine(root, sub)), sub);
        Assert.Equal(Path.Combine(root, "History"), p.History);
    }

    [Fact]
    public void EnvironmentVariableOverride_AsUsedByTheApp_IsHonored()
    {
        // App.xaml.cs resuelve AppPaths.Resolve(Environment.GetEnvironmentVariable("BRANDSTUDIO_DATA"))
        var root = Path.Combine(_dir.Path, "env");
        var old = Environment.GetEnvironmentVariable("BRANDSTUDIO_DATA");
        try
        {
            Environment.SetEnvironmentVariable("BRANDSTUDIO_DATA", root);
            var p = AppPaths.Resolve(Environment.GetEnvironmentVariable("BRANDSTUDIO_DATA"));
            Assert.Equal(root, p.Root);
            Assert.True(Directory.Exists(p.Config));
        }
        finally { Environment.SetEnvironmentVariable("BRANDSTUDIO_DATA", old); }
    }

    [Fact]
    public void PortableFolderNextToExecutable_IsPreferred()
    {
        var portable = Path.Combine(AppContext.BaseDirectory, AppPaths.PortableFolderName);
        var existed = Directory.Exists(portable);
        try
        {
            Directory.CreateDirectory(portable);
            var p = AppPaths.Resolve();
            Assert.True(p.IsPortable);
            Assert.Equal(portable, p.Root);
            Assert.True(Directory.Exists(Path.Combine(portable, "Profiles")));
        }
        finally { if (!existed) Directory.Delete(portable, true); }
    }

    [Fact]
    public void CleanStaleTemp_RemovesOnlyOldJobs()
    {
        var p = AppPaths.Resolve(_dir.Path);
        var old = Directory.CreateDirectory(Path.Combine(p.Temp, "job_old")).FullName;
        var fresh = Directory.CreateDirectory(Path.Combine(p.Temp, "job_new")).FullName;
        Directory.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-3));
        Assert.Equal(1, p.CleanStaleTemp(TimeSpan.FromDays(1)));
        Assert.False(Directory.Exists(old));
        Assert.True(Directory.Exists(fresh));
    }
}

public sealed class SettingsStoreTests : IDisposable
{
    private readonly TempDir _dir = new("settings");
    private readonly AppPaths _paths;
    public SettingsStoreTests() => _paths = AppPaths.Resolve(_dir.Path);
    public void Dispose() => _dir.Dispose();

    private string File_ => Path.Combine(_paths.Config, "settings.json");

    [Fact]
    public void MissingFile_ReturnsDefaults()
    {
        var s = new SettingsStore(_paths).Load();
        Assert.Equal(AppSettings.CurrentVersion, s.Version);
        Assert.Equal(OutputNaming.DefaultPattern, s.NamingPattern);
        Assert.Equal(ValidationLevel.OpenAndSaveInDesktop, s.ValidationLevel);
        Assert.Equal(OverwritePolicy.CreateUnique, s.OverwritePolicy);
        Assert.True(s.ProtectSemanticColors);
        Assert.True(s.ProtectConditionalFormatting);
        Assert.Equal("es-ES", s.Language);
    }

    [Fact]
    public void SaveLoad_RoundTrip_IsVersionedJsonWithEnumNames()
    {
        var store = new SettingsStore(_paths);
        var s = new AppSettings { OutputFolder = @"D:\Salida Ñ", ValidationLevel = ValidationLevel.Structural, OverwritePolicy = OverwritePolicy.Fail, DesktopTimeoutMinutes = 9 };
        s.AddRecentReport(@"C:\a.pbix");
        store.Save(s);
        Assert.False(File.Exists(File_ + ".tmp"));
        var json = File.ReadAllText(File_);
        using (var doc = JsonDocument.Parse(json))
        {
            Assert.Equal(1, doc.RootElement.GetProperty("version").GetInt32());
            Assert.Equal("Structural", doc.RootElement.GetProperty("validationLevel").GetString());
        }
        var back = store.Load();
        Assert.Equal(@"D:\Salida Ñ", back.OutputFolder);
        Assert.Equal(ValidationLevel.Structural, back.ValidationLevel);
        Assert.Equal(OverwritePolicy.Fail, back.OverwritePolicy);
        Assert.Equal(9, back.DesktopTimeoutMinutes);
        Assert.Equal([@"C:\a.pbix"], back.RecentReports);
    }

    [Fact]
    public void PartialJson_FillsMissingPropertiesWithDefaults()
    {
        File.WriteAllText(File_, """{"version":1,"namingPattern":"{cliente}"}""");
        var s = new SettingsStore(_paths).Load();
        Assert.Equal("{cliente}", s.NamingPattern);
        Assert.True(s.AutoCleanTemp);
        Assert.Equal(365, s.HistoryRetentionDays);
    }

    [Fact]
    public void CorruptFile_ReturnsDefaults_AndKeepsBackup()
    {
        File.WriteAllText(File_, "{ esto no es json");
        var s = new SettingsStore(_paths).Load();
        Assert.Equal(OutputNaming.DefaultPattern, s.NamingPattern);
        Assert.True(File.Exists(File_ + ".corrupt"));
    }

    [Fact]
    public void Import_RejectsNewerVersion_AndOversizedFiles()
    {
        var newer = _dir.File("newer.json");
        File.WriteAllText(newer, """{"version":99}""");
        Assert.Throws<InvalidDataException>(() => SettingsStore.Import(newer));
        var big = _dir.File("big.json");
        File.WriteAllText(big, "{\"namingPattern\":\"" + new string('x', 1024 * 1024 + 10) + "\"}");
        Assert.Throws<InvalidDataException>(() => SettingsStore.Import(big));
        var ok = _dir.File("ok.json");
        SettingsStore.Export(new AppSettings { NamingPattern = "{informe}" }, ok);
        Assert.Equal("{informe}", SettingsStore.Import(ok).NamingPattern);
    }

    [Fact]
    public void RecentLists_AreDeduplicatedAndBounded()
    {
        var s = new AppSettings();
        for (var i = 0; i < 20; i++) s.AddRecentReport($@"C:\r{i}.pbix");
        s.AddRecentReport(@"c:\R5.PBIX");
        Assert.Equal(12, s.RecentReports.Count);
        Assert.Equal(@"c:\R5.PBIX", s.RecentReports[0]);
        Assert.Single(s.RecentReports, r => r.Equals(@"C:\r5.pbix", StringComparison.OrdinalIgnoreCase));
        for (var i = 0; i < 10; i++) s.AddRecentProfile("p" + i);
        Assert.Equal(8, s.RecentProfiles.Count);
    }
}

public sealed class HistoryStoreTests : IDisposable
{
    private readonly TempDir _dir = new("history");
    private readonly AppPaths _paths;
    public HistoryStoreTests() => _paths = AppPaths.Resolve(_dir.Path);
    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        _dir.Dispose();
    }

    private JobResult Job(string client, JobStatus status, DateTimeOffset? when = null, string? output = null)
    {
        var job = new BrandingJob { SourcePath = @"C:\in\Ventas.pbix", OutputPath = output ?? @"C:\out\x.pbix", ClientName = client, ProfileName = "Perfil " + client, Configuration = Fakes.Map(("#005A9C", "#692D35")) };
        job.Configuration.Images.Add(new ImageReplacement { ResourceName = "logo.png", NewImage = [1, 2, 3] });
        var r = new JobResult { Job = job, Status = status, OutputPath = output, StartedAt = when ?? DateTimeOffset.Now, Duration = TimeSpan.FromSeconds(75) };
        r.Checks.Add(new ValidationCheck("A", "B", CheckStatus.Passed, "ok"));
        return r;
    }

    [Fact]
    public void Record_Query_Search_Filter()
    {
        var h = new HistoryStore(_paths);
        var e1 = h.Record(Job("Acme", JobStatus.Validated));
        h.Record(Job("Globex", JobStatus.Failed));
        Assert.True(e1.Id > 0);
        Assert.True(File.Exists(e1.HtmlReport));
        Assert.True(File.Exists(Path.Combine(e1.ReportFolder!, "informe.json")));

        var all = h.Query();
        Assert.Equal(2, all.Count);
        Assert.Equal(["Acme"], h.Query("acm").Select(e => e.Client).ToArray());
        Assert.Equal(["Globex"], h.Query(status: JobStatus.Failed).Select(e => e.Client).ToArray());
        Assert.Empty(h.Query("'; DROP TABLE history; --"));
        Assert.Equal(2, h.Query().Count);
        var acme = all.Single(e => e.Client == "Acme");
        Assert.Equal("1 min 15 s", acme.DurationLabel);
        Assert.Equal(JobStatus.Validated, acme.Status);

        // Repetir una operación: la configuración y las imágenes se recuperan
        var cfg = HistoryStore.LoadConfiguration(acme)!;
        Assert.Equal("#692D35", cfg.Configuration.ColorMappings.Single().Target);
        Assert.Equal(new byte[] { 1, 2, 3 }, cfg.Configuration.Images.Single().NewImage);
    }

    [Fact]
    public void Delete_RemovesEntryAndReportFolder_ButNeverTheGeneratedPbix()
    {
        var h = new HistoryStore(_paths);
        var pbix = _dir.File("generado.pbix");
        File.WriteAllText(pbix, "pbix");
        var e = h.Record(Job("Acme", JobStatus.Validated, output: pbix));
        Assert.True(e.OutputExists);
        h.Delete(e.Id);
        Assert.Empty(h.Query());
        Assert.False(Directory.Exists(e.ReportFolder));
        Assert.True(File.Exists(pbix));
    }

    [Fact]
    public void Prune_And_Clear()
    {
        var h = new HistoryStore(_paths);
        h.Record(Job("Viejo", JobStatus.Validated, DateTimeOffset.Now.AddDays(-400)));
        h.Record(Job("Nuevo", JobStatus.Validated));
        Assert.Equal(1, h.PruneOlderThan(365));
        Assert.Equal(["Nuevo"], h.Query().Select(e => e.Client).ToArray());
        h.Clear();
        Assert.Empty(h.Query());
        // Persistencia entre instancias
        h.Record(Job("Persistente", JobStatus.Failed));
        Assert.Single(new HistoryStore(_paths).Query());
    }

    [Fact]
    public void ExportCsv_NeutralizesFormulas()
    {
        var h = new HistoryStore(_paths);
        h.Record(Job("=HYPERLINK(\"http://x\")", JobStatus.Validated));
        var csv = _dir.File("h.csv");
        HistoryStore.ExportCsv(h.Query(), csv);
        var text = File.ReadAllText(csv);
        Assert.Contains("\"'=HYPERLINK(\"\"http://x\"\")\"", text);
    }
}

public sealed class AppLogAndThemeStoreTests : IDisposable
{
    private readonly TempDir _dir = new("log");
    private readonly AppPaths _paths;
    public AppLogAndThemeStoreTests() => _paths = AppPaths.Resolve(_dir.Path);
    public void Dispose() => _dir.Dispose();

    [Fact]
    public void Log_WritesJsonLines_AndRespectsLevel()
    {
        var log = new AppLog(_paths) { Level = LogLevel.Warning };
        var seen = new List<AppLog.LogEntry>();
        log.Written += seen.Add;
        log.Info("x", "no debe escribirse");
        log.Warn("Pipeline", "aviso\ncon salto");
        log.Error("Pipeline", "fallo", new IOException("disco"));
        var lines = File.ReadAllLines(Directory.GetFiles(log.Directory, "brandstudio-*.jsonl").Single());
        Assert.Equal(2, lines.Length);
        Assert.Equal(2, seen.Count);
        foreach (var l in lines) JsonDocument.Parse(l).Dispose();
        Assert.Contains("IOException: disco", lines[1]);
        Assert.DoesNotContain(lines, l => l.Contains("no debe escribirse"));
    }

    [Fact]
    public void ThemeStore_SaveListImportDelete()
    {
        var store = new ThemeStore(_paths);
        var t = ThemeDocument.CreateEmpty("Tema: Cliente/1");
        t.DataColors = [BrandStudio.Core.ColorEngine.ColorValue.Parse("#692D35")];
        var p1 = store.Save(t);
        var p2 = store.Save(t);
        Assert.NotEqual(p1, p2); // nunca sobrescribe otro tema con el mismo nombre
        Assert.Equal("Tema_ Cliente_1.json", Path.GetFileName(p1));
        File.WriteAllText(Path.Combine(_paths.Themes, "roto.json"), "{");
        var list = store.List();
        Assert.Equal(2, list.Count);
        Assert.All(list, x => Assert.Equal(1, x.ColorCount));
        store.Delete(p2);
        Assert.False(File.Exists(p2));
        // No borra archivos fuera de la biblioteca
        var outside = _dir.File("fuera.json");
        File.WriteAllText(outside, "{}");
        store.Delete(outside);
        Assert.True(File.Exists(outside));
    }
}
