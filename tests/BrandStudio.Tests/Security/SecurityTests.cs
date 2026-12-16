using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using BrandStudio.Core.Common;
using BrandStudio.Core.ImageEngine;
using BrandStudio.Core.PowerBI;
using BrandStudio.Core.PowerBI.Pbip;
using BrandStudio.Core.PowerBI.Pbix;
using BrandStudio.Core.Processing;
using BrandStudio.Core.Profiles;
using BrandStudio.Tests.Support;
using BrandStudio.Tests.Unit;
using Xunit;
using S = BrandStudio.Tests.Support.SyntheticReport;

namespace BrandStudio.Tests.Security;

public sealed class ZipSlipTests : IDisposable
{
    private readonly TempDir _dir = new("zipslip");
    public void Dispose() => _dir.Dispose();

    [Theory]
    [InlineData("../../evil.txt")]
    [InlineData("Report/../../../evil.txt")]
    [InlineData(@"Report\..\..\evil.txt")]
    [InlineData("/etc/passwd")]
    [InlineData(@"C:\Windows\evil.dll")]
    [InlineData("Report/definition/CON")]
    public void Pbix_WithMaliciousEntry_IsRejected(string entry)
    {
        var path = _dir.File("slip.pbix");
        var entries = S.ReportFiles().Select(kv => KeyValuePair.Create("Report/" + kv.Key, kv.Value)).ToList();
        entries.Add(KeyValuePair.Create(entry, "pwned"u8.ToArray()));
        S.WriteZip(path, entries);
        var ex = Assert.Throws<BrandStudioException>(() => ZipPackage.Open(path));
        Assert.Equal(ErrorCode.UnsafeContent, ex.Code);
        Assert.Equal(ErrorCode.UnsafeContent, Assert.Throws<BrandStudioException>(() => ReportLoader.Load(path)).Code);
        Assert.False(File.Exists(Path.Combine(_dir.Path, "..", "evil.txt")));
    }

    [Fact]
    public void ResourcePackageItem_WithTraversalPath_IsIgnoredWithWarning()
    {
        var path = S.WritePbix(_dir.File("r.pbix"), files =>
        {
            var json = Encoding.UTF8.GetString(files["definition/report.json"]).Replace($"\"path\": \"{S.LogoName}\"", "\"path\": \"../../../../Windows/win.ini\"");
            files["definition/report.json"] = Encoding.UTF8.GetBytes(json);
        });
        var a = Fakes.Analyze(path);
        Assert.DoesNotContain(a.Document.Resources, r => r.Name == S.LogoName);
        Assert.Contains(a.Warnings, w => w.Contains(S.LogoName));
    }

    [Fact]
    public void ReportFileSet_RejectsUnsafeWrites()
    {
        var set = new ReportFileSet();
        Assert.Equal(ErrorCode.UnsafeContent, Assert.Throws<BrandStudioException>(() => set.Write("../x.json", [1])).Code);
        Assert.Equal(ErrorCode.UnsafeContent, Assert.Throws<BrandStudioException>(() => set.Write("C:/x.json", [1])).Code);
    }

    [Fact]
    public void Pbip_WithReportPathOutsideProject_IsRejected()
    {
        var root = _dir.Sub("proj");
        var pbip = S.WritePbip(root);
        File.WriteAllText(pbip, """{"version":"1.0","artifacts":[{"report":{"path":"../otro/Informe.Report"}}]}""");
        Assert.Equal(ErrorCode.UnsafeContent, Assert.Throws<BrandStudioException>(() => PbipProject.Open(pbip)).Code);
    }

    [Fact]
    public void Pbip_WithSemanticModelOutsideProject_IsRejected()
    {
        var root = _dir.Sub("proj");
        var pbip = S.WritePbip(root);
        File.WriteAllText(Path.Combine(root, "Informe.Report", "definition.pbir"), """{"version":"4.0","datasetReference":{"byPath":{"path":"../../fuera/M.SemanticModel"}}}""");
        Assert.Equal(ErrorCode.UnsupportedFormat, Assert.Throws<BrandStudioException>(() => PbipProject.Open(pbip)).Code);
    }

    [Fact]
    public void Pbip_WithSemanticModelInSiblingFolderSharingPrefix_IsRejected()
    {
        var root = _dir.Sub("proj");
        var pbip = S.WritePbip(root);
        var sibling = Path.Combine(_dir.Path, "proj_evil", "M.SemanticModel");
        Directory.CreateDirectory(sibling);
        File.WriteAllText(Path.Combine(sibling, "model.bim"), "{}");
        File.WriteAllText(Path.Combine(root, "Informe.Report", "definition.pbir"), """{"version":"4.0","datasetReference":{"byPath":{"path":"../../proj_evil/M.SemanticModel"}}}""");
        Assert.Equal(ErrorCode.UnsupportedFormat, Assert.Throws<BrandStudioException>(() => PbipProject.Open(pbip)).Code);
    }

    [Fact]
    public void Pbip_SiblingPrefixModel_IsStillBlockedWhenCopying()
    {
        // Defensa en profundidad: aunque Open lo acepte, la copia aislada no sale del directorio de trabajo
        var root = _dir.Sub("proj");
        var pbip = S.WritePbip(root);
        var sibling = Path.Combine(_dir.Path, "proj_evil", "M.SemanticModel");
        Directory.CreateDirectory(sibling);
        File.WriteAllText(Path.Combine(sibling, "model.bim"), "{}");
        File.WriteAllText(Path.Combine(root, "Informe.Report", "definition.pbir"), """{"version":"4.0","datasetReference":{"byPath":{"path":"../../proj_evil/M.SemanticModel"}}}""");
        try
        {
            var p = PbipProject.Open(pbip);
            Assert.Equal(ErrorCode.UnsafeContent, Assert.Throws<BrandStudioException>(() => p.CopyTo(_dir.File("copia"))).Code);
        }
        catch (BrandStudioException) { /* rechazo temprano: también correcto */ }
        Assert.Single(Directory.GetFiles(Path.Combine(_dir.Path, "proj_evil"), "*", SearchOption.AllDirectories));
    }
}

public class SvgSanitizerTests
{
    private static BrandStudioException Reject(string svg) =>
        Assert.Throws<BrandStudioException>(() => ImageInspector.Inspect(Encoding.UTF8.GetBytes(svg)));

    [Theory]
    [InlineData("""<svg xmlns="http://www.w3.org/2000/svg"><script>alert(1)</script></svg>""")]
    [InlineData("""<svg xmlns="http://www.w3.org/2000/svg"><SCRIPT>alert(1)</SCRIPT></svg>""")]
    [InlineData("""<svg xmlns="http://www.w3.org/2000/svg" onload="alert(1)"/>""")]
    [InlineData("""<svg xmlns="http://www.w3.org/2000/svg"><rect onclick="x()" width="1" height="1"/></svg>""")]
    [InlineData("""<svg xmlns="http://www.w3.org/2000/svg"><foreignObject><div xmlns="http://www.w3.org/1999/xhtml">x</div></foreignObject></svg>""")]
    [InlineData("""<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink"><image xlink:href="https://evil.example/x.png" width="1" height="1"/></svg>""")]
    [InlineData("""<svg xmlns="http://www.w3.org/2000/svg"><image href="file:///C:/Windows/win.ini" width="1" height="1"/></svg>""")]
    [InlineData("""<svg xmlns="http://www.w3.org/2000/svg"><use href="//evil.example/s.svg#a"/></svg>""")]
    [InlineData("""<svg xmlns="http://www.w3.org/2000/svg"><a href="javascript:alert(1)"><rect width="1" height="1"/></a></svg>""")]
    [InlineData("""<svg xmlns="http://www.w3.org/2000/svg"><rect style="fill:url('https://evil.example/f')" width="1" height="1"/></svg>""")]
    [InlineData("""<svg xmlns="http://www.w3.org/2000/svg"><rect fill="url(http://evil.example/#g)" width="1" height="1"/></svg>""")]
    [InlineData("""<svg xmlns="http://www.w3.org/2000/svg"><animate attributeName="href" values="javascript:alert(1)"/></svg>""")]
    [InlineData("""<svg xmlns="http://www.w3.org/2000/svg"><iframe src="x"/></svg>""")]
    [InlineData("""<svg xmlns="http://www.w3.org/2000/svg"><embed src="x"/></svg>""")]
    public void ActiveOrExternalContent_IsRejected(string svg) => Assert.Equal(ErrorCode.UnsafeContent, Reject(svg).Code);

    [Theory]
    [InlineData("""<?xml version="1.0"?><!DOCTYPE svg [<!ENTITY xxe SYSTEM "file:///C:/Windows/win.ini">]><svg xmlns="http://www.w3.org/2000/svg"><text>&xxe;</text></svg>""")]
    [InlineData("""<?xml version="1.0"?><!DOCTYPE svg PUBLIC "-//W3C//DTD SVG 1.1//EN" "http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd"><svg xmlns="http://www.w3.org/2000/svg"/>""")]
    [InlineData("""<?xml version="1.0"?><!DOCTYPE lolz [<!ENTITY lol "lol"><!ENTITY lol2 "&lol;&lol;&lol;&lol;&lol;">]><svg xmlns="http://www.w3.org/2000/svg"><text>&lol2;</text></svg>""")]
    public void Dtd_AndXxe_AreRejected(string svg)
    {
        var ex = Reject(svg);
        Assert.True(ex.Code is ErrorCode.InvalidImage or ErrorCode.UnsafeContent, ex.Code.ToString());
    }

    [Theory]
    [InlineData("""<svg xmlns="http://www.w3.org/2000/svg"><rect></svg>""")]
    [InlineData("""<svg xmlns="http://www.w3.org/2000/svg" width="10" """)]
    public void MalformedXml_IsRejected(string svg) => Assert.Equal(ErrorCode.InvalidImage, Reject(svg).Code);

    [Fact]
    public void ExternalReferenceInsideStyleElement_IsRejected() =>
        Assert.Equal(ErrorCode.UnsafeContent, Reject("""<svg xmlns="http://www.w3.org/2000/svg"><style>@import url(https://evil.example/x.css); rect{fill:url(http://evil.example/p.svg#g)}</style><rect width="1" height="1"/></svg>""").Code);

    [Theory]
    [InlineData("""<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="10" height="10"><defs><linearGradient id="g"><stop offset="0" stop-color="#692D35"/></linearGradient></defs><rect fill="url(#g)" width="10" height="10"/><use xlink:href="#g"/></svg>""")]
    [InlineData("""<svg xmlns="http://www.w3.org/2000/svg" width="10" height="10"><image href="data:image/png;base64,iVBORw0KGgo=" width="1" height="1"/><!-- comentario --></svg>""")]
    [InlineData("""<?xml version="1.0" encoding="UTF-8"?><svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><style>rect{fill:#692D35}</style><rect width="10" height="10"/></svg>""")]
    public void SafeSvg_IsAccepted(string svg) => Assert.Equal(ImageFormat.Svg, ImageInspector.Inspect(Encoding.UTF8.GetBytes(svg)).Format);

    [Fact]
    public void PrefixedSvgWithScript_IsRejected()
    {
        // El elemento raíz con prefijo de espacio de nombres no se reconoce como SVG: se rechaza igualmente
        var ex = Reject("""<s:svg xmlns:s="http://www.w3.org/2000/svg"><s:script>alert(1)</s:script></s:svg>""");
        Assert.True(ex.Code is ErrorCode.InvalidImage or ErrorCode.UnsafeContent, ex.Code.ToString());
    }

    [Fact]
    public void SvgWithoutSvgRoot_IsRejected()
    {
        Assert.Throws<BrandStudioException>(() => SvgSanitizer.EnsureSafe("<?xml version=\"1.0\"?><html/>"u8.ToArray()));
    }
}

public sealed class OddImageInputTests
{
    private static ErrorCode Code(byte[] data) => Assert.Throws<BrandStudioException>(() => ImageInspector.Inspect(data)).Code;

    [Fact]
    public void Empty_Unknown_AndTruncated_AreRejected()
    {
        Assert.Equal(ErrorCode.InvalidImage, Code([]));
        Assert.Equal(ErrorCode.InvalidImage, Code("GIF8"u8.ToArray()));
        Assert.Equal(ErrorCode.InvalidImage, Code(Encoding.UTF8.GetBytes("MZ\x90\0 ejecutable")));
        var png = TestImages.SolidPng(50, 50, 1, 2, 3);
        Assert.Equal(ErrorCode.InvalidImage, Code(png[..20]));
        Assert.Equal(ErrorCode.InvalidImage, Code([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0]));
        Assert.Equal(ErrorCode.InvalidImage, Code([0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3]));
        Assert.Equal(ErrorCode.InvalidImage, Code("RIFF\0\0\0\0WEBPVP8 garbage"u8.ToArray()));
    }

    [Fact]
    public void Oversized_IsRejectedBeforeDecoding()
    {
        var big = new byte[ImageInspector.MaxImageBytes + 1];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(big, 0);
        var ex = Assert.Throws<BrandStudioException>(() => ImageInspector.Inspect(big));
        Assert.Equal(ErrorCode.InvalidImage, ex.Code);
        Assert.Contains("50 MB", ex.Message);
    }

    [Fact]
    public void ExcessivePixelDimensions_AreRejected()
    {
        var wide = TestImages.Png(ImageInspector.MaxPixelDimension + 1, 1, (_, _) => (1, 2, 3, 255));
        Assert.Equal(ErrorCode.InvalidImage, Code(wide));
    }

    [Fact]
    public void ExtremeAspectRatios_AndTinyImages_AreHandled()
    {
        var tiny = ImageInspector.Inspect(TestImages.SolidPng(1, 1, 0, 0, 0, 0));
        Assert.Equal((1, 1, true), (tiny.Width, tiny.Height, tiny.HasTransparency));
        var strip = LogoComposer.ComposeRaster(TestImages.SolidPng(4000, 1, 200, 0, 0), 300, 300, new LogoPlacementOptions());
        var (px, w, h) = TestImages.DecodeBgra(strip);
        Assert.Equal(w, h);
        // Lienzo absurdo: se acota a un tamaño razonable en lugar de reservar memoria ilimitada
        var (_, w2, h2) = TestImages.DecodeBgra(LogoComposer.ComposeRaster(TestImages.SolidPng(10, 10, 1, 2, 3), 100000, 1, new LogoPlacementOptions()));
        Assert.True(w2 <= 4096 * 4 && h2 <= 4096 * 4);
        _ = px;
    }
}

public sealed class MalformedInputTests : IDisposable
{
    private readonly TempDir _dir = new("malformed");
    public void Dispose() => _dir.Dispose();

    private static ErrorCode LoadCode(string path) => Assert.Throws<BrandStudioException>(() => ReportLoader.Load(path)).Code;

    [Fact]
    public void RandomBytes_EmptyFile_AndWrongExtension_AreRejectedCleanly()
    {
        var rnd = _dir.File("random.pbix");
        var bytes = new byte[4096];
        new Random(3).NextBytes(bytes);
        File.WriteAllBytes(rnd, bytes);
        Assert.Equal(ErrorCode.CorruptFile, LoadCode(rnd));

        var empty = _dir.File("empty.pbix");
        File.WriteAllBytes(empty, []);
        Assert.Equal(ErrorCode.CorruptFile, LoadCode(empty));

        var txt = _dir.File("x.pbit");
        File.WriteAllText(txt, "x");
        Assert.Equal(ErrorCode.UnsupportedFormat, LoadCode(txt));
        Assert.Equal(ErrorCode.FileNotFound, LoadCode(_dir.File("noexiste.pbix")));
    }

    [Fact]
    public void EncryptedCompoundFile_IsRejectedAsProtected()
    {
        var f = _dir.File("cifrado.pbix");
        File.WriteAllBytes(f, [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0, 0, 0, 0]);
        Assert.Equal(ErrorCode.EncryptedOrProtected, LoadCode(f));
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(0.9)]
    [InlineData(0.999)]
    public void TruncatedPbix_IsRejectedAsCorrupt(double fraction)
    {
        var full = File.ReadAllBytes(S.WritePbix(_dir.File("full.pbix")));
        var t = _dir.File($"trunc_{fraction}.pbix");
        File.WriteAllBytes(t, full[..(int)(full.Length * fraction)]);
        Assert.Equal(ErrorCode.CorruptFile, LoadCode(t));
    }

    [Fact]
    public void CentralDirectoryOutOfBounds_IsRejected()
    {
        var bytes = File.ReadAllBytes(S.WritePbix(_dir.File("full.pbix")));
        // EOCD al final (sin comentario): desplazamiento del directorio central en +16
        var eocd = bytes.Length - 22;
        Assert.Equal(0x06054b50u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(eocd)));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(eocd + 16), 0x7FFFFFF0);
        var f = _dir.File("bad_cd.pbix");
        File.WriteAllBytes(f, bytes);
        Assert.Equal(ErrorCode.CorruptFile, LoadCode(f));
    }

    [Fact]
    public void CorruptedEntryData_IsDetectedByCrcValidation()
    {
        var path = S.WritePbix(_dir.File("full.pbix"));
        var pkg = ZipPackage.Open(path);
        var dm = pkg.Find("DataModel")!;
        var bytes = File.ReadAllBytes(path);
        // DataModel se almacena sin compresión: alterar un byte de sus datos
        var nameLen = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan((int)dm.LocalHeaderOffset + 26));
        var extraLen = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan((int)dm.LocalHeaderOffset + 28));
        bytes[dm.LocalHeaderOffset + 30 + nameLen + extraLen + 100] ^= 0xFF;
        var f = _dir.File("crc.pbix");
        File.WriteAllBytes(f, bytes);
        Assert.Equal(["DataModel"], ZipPackage.Open(f).VerifyCrc());
        Assert.Empty(ZipPackage.Open(path).VerifyCrc());
    }

    [Fact]
    public void ZipWithoutReportDefinition_IsUnsupported()
    {
        var f = _dir.File("noreport.pbix");
        S.WriteZip(f, [KeyValuePair.Create("DataModel", new byte[] { 1, 2, 3 })]);
        Assert.Equal(ErrorCode.UnsupportedFormat, LoadCode(f));
    }

    [Theory]
    [InlineData("definition/report.json", "{ \"themeCollection\": ")]
    [InlineData("definition/report.json", "[]")]
    [InlineData("definition/pages/pages.json", "{\"pageOrder\": [")]
    public void MalformedDefinitionJson_IsRejectedWithoutCrash(string file, string content)
    {
        var path = S.WritePbix(_dir.File("bad.pbix"), f => f[file] = Encoding.UTF8.GetBytes(content));
        Assert.Equal(ErrorCode.CorruptFile, LoadCode(path));
    }

    [Fact]
    public void MalformedVisualJson_IsSkippedWithWarning()
    {
        var path = S.WritePbix(_dir.File("badvisual.pbix"), f => f["definition/pages/p1/visuals/v2/visual.json"] = "{ roto"u8.ToArray());
        var a = Fakes.Analyze(path);
        Assert.Equal(S.VisualCount - 1, a.VisualCount);
        Assert.Contains(a.Warnings, w => w.Contains("no legible", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void MalformedThemeJson_IsReportedAsWarning()
    {
        var path = S.WritePbix(_dir.File("badtheme.pbix"), f => f[$"StaticResources/RegisteredResources/{S.ThemeName}"] = "{ \"name\": "u8.ToArray());
        var a = Fakes.Analyze(path);
        Assert.Null(a.CustomTheme);
        Assert.Contains(a.Warnings, w => w.Contains("Tema personalizado no legible"));
    }

    [Fact]
    public void ThemeWithNonStringDataColors_DoesNotCrashAnalysis()
    {
        var path = S.WritePbix(_dir.File("numtheme.pbix"), f => f[$"StaticResources/RegisteredResources/{S.ThemeName}"] = """{"name":"x","dataColors":[5,null,{"a":1},"#005A9C"]}"""u8.ToArray());
        var ex = Record.Exception(() => Fakes.Analyze(path));
        Assert.True(ex is null or BrandStudioException, ex?.GetType().Name + ": " + ex?.Message);
    }

    [Fact]
    public void LayoutWithMalformedEmbeddedVisualConfig_IsSkippedWithWarning()
    {
        var path = S.WriteLegacyPbix(_dir.File("legacy.pbix"));
        var a = Fakes.Analyze(path);
        Assert.Equal(2, a.VisualCount);
        // Variante con un config incrustado roto
        var pkg = ZipPackage.Open(path);
        var layout = Encoding.Unicode.GetString(pkg.ReadAllBytes("Report/Layout"));
        var broken = layout.Replace("\"config\":\"{\\\"name\\\":\\\"lv2\\\"", "\"config\":\"{\\\"name\\\" \\\"lv2\\\"");
        Assert.NotEqual(layout, broken);
        var f = _dir.File("legacy_broken.pbix");
        var parts = pkg.Entries.Select(e => KeyValuePair.Create(e.Name, e.Name == "Report/Layout" ? Encoding.Unicode.GetBytes(broken) : pkg.ReadAllBytes(e.Name))).ToList();
        S.WriteZip(f, parts);
        var b = Fakes.Analyze(f);
        Assert.Equal(1, b.VisualCount);
        Assert.Contains(b.Warnings, w => w.Contains("no legible"));
    }

    [Fact]
    public async Task Pipeline_OnCorruptInput_FailsCleanly_WithoutOutput()
    {
        var src = _dir.File("corrupto.pbix");
        File.WriteAllBytes(src, File.ReadAllBytes(S.WritePbix(_dir.File("ok.pbix")))[..3000]);
        var tmp = _dir.Sub("tmp");
        var job = new BrandingJob { SourcePath = src, OutputPath = _dir.File("out\\r.pbix"), Configuration = Fakes.Map((S.Primary, "#692D35")) };
        var r = await new BrandingPipeline(tmp, null).RunAsync(job, null, TestContext.Current.CancellationToken);
        Assert.Equal(JobStatus.Failed, r.Status);
        Assert.NotEmpty(r.Errors);
        Assert.Null(r.OutputPath);
        Assert.False(Directory.Exists(_dir.File("out")) && Directory.EnumerateFileSystemEntries(_dir.File("out")).Any());
        Assert.Empty(Directory.EnumerateFileSystemEntries(tmp));
    }
}

public sealed class ProfileImportSecurityTests : IDisposable
{
    private readonly TempDir _dir = new("pbbrand");
    public void Dispose() => _dir.Dispose();

    private string Package(string profileJson, params (string Name, byte[] Data)[] extra)
    {
        var path = _dir.File(Guid.NewGuid().ToString("N")[..6] + ".pbbrand");
        using var fs = File.Create(path);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);
        if (profileJson.Length > 0)
            using (var w = new StreamWriter(zip.CreateEntry("profile.json").Open())) w.Write(profileJson);
        foreach (var (n, d) in extra)
            using (var s = zip.CreateEntry(n).Open()) s.Write(d);
        return path;
    }

    private static string ProfileJsonWithLogo(string fileName) =>
        JsonSerializer.Serialize(new BrandProfile { ClientName = "x", Logos = [new ProfileLogo { Name = "l", FileName = fileName }] }, ProfileJson.Options);

    private static ErrorCode ReadCode(string path) => Assert.Throws<BrandStudioException>(() => ProfileStore.ReadPackage(path)).Code;

    [Theory]
    [InlineData(@"C:\Users\victima\logo.png")]
    [InlineData("C:/logo.png")]
    [InlineData("/etc/logo.png")]
    [InlineData("../logo.png")]
    [InlineData(@"..\..\logo.png")]
    [InlineData("sub/logo.png")]
    [InlineData("logo.exe")]
    [InlineData("CON.png")]
    [InlineData("")]
    public void LogoFileNames_WithAbsoluteOrTraversalPaths_AreRejected(string fileName)
    {
        var p = Package(ProfileJsonWithLogo(fileName), ("logos/logo.png", TestImages.SolidPng(2, 2, 1, 2, 3)));
        Assert.Equal(ErrorCode.InvalidProfile, ReadCode(p));
    }

    [Theory]
    [InlineData("../../evil.png")]
    [InlineData("logos/../../evil.png")]
    [InlineData("/abs.png")]
    [InlineData("C:/abs.png")]
    public void ZipEntries_WithTraversal_AreRejected(string entry)
    {
        var p = Package(ProfileJsonWithLogo("logo.png"), ("logos/logo.png", TestImages.SolidPng(2, 2, 1, 2, 3)), (entry, [1, 2, 3]));
        Assert.Equal(ErrorCode.UnsafeContent, ReadCode(p));
    }

    [Fact]
    public void MaliciousSvgLogo_IsRejected()
    {
        var p = Package(ProfileJsonWithLogo("logo.svg"), ("logos/logo.svg", """<svg xmlns="http://www.w3.org/2000/svg" onload="alert(1)"/>"""u8.ToArray()));
        Assert.Equal(ErrorCode.UnsafeContent, ReadCode(p));
    }

    [Fact]
    public void FakeImageLogo_IsRejected()
    {
        var p = Package(ProfileJsonWithLogo("logo.png"), ("logos/logo.png", "MZ not a png"u8.ToArray()));
        Assert.Equal(ErrorCode.InvalidImage, ReadCode(p));
    }

    [Fact]
    public void MissingProfileJson_MissingLogo_NotAZip_NewerVersion_TooManyEntries()
    {
        Assert.Equal(ErrorCode.InvalidProfile, ReadCode(Package("", ("logos/a.png", [1]))));
        Assert.Equal(ErrorCode.InvalidProfile, ReadCode(Package(ProfileJsonWithLogo("falta.png"))));
        var notZip = _dir.File("nozip.pbbrand");
        File.WriteAllText(notZip, "esto no es un zip, aunque sea largo................................");
        Assert.Equal(ErrorCode.InvalidProfile, ReadCode(notZip));
        Assert.Equal(ErrorCode.InvalidProfile, ReadCode(Package(JsonSerializer.Serialize(new BrandProfile { ClientName = "x", SchemaVersion = 2 }, ProfileJson.Options))));
        Assert.Equal(ErrorCode.InvalidProfile, ReadCode(Package("{ roto")));
        var many = Enumerable.Range(0, 205).Select(i => ($"extra/{i}.txt", new byte[] { 1 })).ToArray();
        Assert.Equal(ErrorCode.InvalidProfile, ReadCode(Package(ProfileJsonWithLogo("logo.png"), many)));
        Assert.Equal(ErrorCode.FileNotFound, ReadCode(_dir.File("noexiste.pbbrand")));
    }

    [Fact]
    public void ValidPackage_IsImported_AndNothingIsWrittenOutsideTheStore()
    {
        var p = ProfileStoreTests.SampleProfile(_dir.Path);
        var pkg = _dir.File("ok.pbbrand");
        ProfileStore.Export(p, pkg);
        var store = new ProfileStore(_dir.Sub("store"));
        var imported = store.Import(pkg);
        var files = Directory.GetFiles(store.Root, "*", SearchOption.AllDirectories);
        Assert.All(files, f => Assert.StartsWith(Path.Combine(store.Root, imported.Id), f));
        Assert.Equal(3, files.Length);
    }
}
