using System.IO.Compression;
using System.Text;
using System.Text.Json;
using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.Common;
using BrandStudio.Core.Processing;
using BrandStudio.Core.Profiles;
using BrandStudio.Core.TextEngine;
using BrandStudio.Tests.Support;
using Xunit;
using S = BrandStudio.Tests.Support.SyntheticReport;

namespace BrandStudio.Tests.Unit;

public sealed class ProfileStoreTests : IDisposable
{
    private readonly TempDir _dir = new("profiles");
    public void Dispose() => _dir.Dispose();

    internal static BrandProfile SampleProfile(string dir)
    {
        var p = new BrandProfile { ClientName = "Cliente Ñandú", CommercialName = "Ñandú & Co", Notes = "Notas" };
        var png = Path.Combine(dir, "logo principal.png");
        File.WriteAllBytes(png, TestImages.Png(90, 30, (x, _) => x < 5 ? ((byte)0, (byte)0, (byte)0, (byte)0) : ((byte)105, (byte)45, (byte)53, (byte)255)));
        var svg = Path.Combine(dir, "logo.svg");
        File.WriteAllText(svg, """<svg xmlns="http://www.w3.org/2000/svg" width="10" height="10"><circle cx="5" cy="5" r="4" fill="#692D35"/></svg>""");
        ProfileStore.AddLogo(p, png);
        ProfileStore.AddLogo(p, svg, "Alternativo");
        p.Palette.Primary = ColorValue.Parse("#692D35");
        p.Palette.Accents.Add(ColorValue.Parse("#EAB308"));
        p.ColorMappings.Add(new ColorMapping { Source = S.Primary, Target = "#692D35" });
        p.ProtectedColors.Add("#E81123");
        p.TextRules.Add(new TextRule { Find = S.ClientText, Replace = "Ñandú & Co", WholeWord = true });
        p.Exceptions.ExcludedPageNames.Add("Detalle");
        p.LogoRules.Add(new LogoRule { ResourceName = S.LogoName, LogoId = p.Logos[0].Id });
        p.ThemeJson = """{"name":"Ñandú","dataColors":["#692D35"]}""";
        return p;
    }

    [Fact]
    public void Export_Import_RoundTrip_IncludesEmbeddedImages_WithoutAbsolutePaths()
    {
        var p = SampleProfile(_dir.Path);
        var pkg = _dir.File("cliente.pbbrand");
        ProfileStore.Export(p, pkg);
        Assert.False(File.Exists(pkg + ".tmp"));

        using (var zip = ZipFile.OpenRead(pkg))
        {
            Assert.Equal(["logos/logo principal.png", "logos/logo.svg", "profile.json"], zip.Entries.Select(e => e.FullName).Order().ToArray());
            using var r = new StreamReader(zip.GetEntry("profile.json")!.Open());
            var json = r.ReadToEnd();
            foreach (var value in StringValues(JsonDocument.Parse(json).RootElement))
            {
                Assert.DoesNotContain(_dir.Path, value, StringComparison.OrdinalIgnoreCase);
                Assert.False(System.Text.RegularExpressions.Regex.IsMatch(value, @"^[A-Za-z]:[\\/]|^\\\\"), "ruta absoluta en el perfil: " + value);
            }
            Assert.Equal(1, JsonDocument.Parse(json).RootElement.GetProperty("schemaVersion").GetInt32());
        }

        var back = ProfileStore.ReadPackage(pkg);
        Assert.Equal(p.Id, back.Id);
        Assert.Equal(p.DisplayName, back.DisplayName);
        Assert.Equal(p.Palette.Primary, back.Palette.Primary);
        Assert.Equal(p.Palette.Accents, back.Palette.Accents);
        Assert.Equal(p.ColorMappings.Single().Target, back.ColorMappings.Single().Target);
        Assert.Equal(p.TextRules.Single().Replace, back.TextRules.Single().Replace);
        Assert.True(back.TextRules.Single().WholeWord);
        Assert.Equal(["Detalle"], back.Exceptions.ExcludedPageNames);
        Assert.Equal(p.ThemeJson, back.ThemeJson);
        Assert.Equal(p.PrimaryLogoId, back.PrimaryLogoId);
        for (var i = 0; i < p.Logos.Count; i++)
        {
            Assert.Equal(p.Logos[i].FileName, back.Logos[i].FileName);
            Assert.Equal(p.Logos[i].Data, back.Logos[i].Data);
        }
    }

    private static IEnumerable<string> StringValues(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.String => [e.GetString()!],
        JsonValueKind.Object => e.EnumerateObject().SelectMany(p => StringValues(p.Value)),
        JsonValueKind.Array => e.EnumerateArray().SelectMany(StringValues),
        _ => [],
    };

    [Fact]
    public void Store_Save_Load_Find_Duplicate_Delete()
    {
        var store = new ProfileStore(_dir.Sub("store"));
        var p = SampleProfile(_dir.Path);
        store.Save(p);
        Assert.True(File.Exists(Path.Combine(store.Root, p.Id, "profile.json")));
        Assert.True(File.Exists(Path.Combine(store.Root, p.Id, "logos", "logo principal.png")));

        var found = store.Find(p.Id)!;
        Assert.Equal(p.Logos[0].Data, found.Logos[0].Data);
        Assert.Null(store.Find("noexiste"));

        var dup = p.Duplicate("Otro Cliente");
        Assert.NotEqual(p.Id, dup.Id);
        Assert.Equal(p.Logos[1].Data, dup.Logos[1].Data);
        store.Save(dup);
        Assert.Equal(["Ñandú & Co", "Otro Cliente"], store.LoadAll().Select(x => x.DisplayName).ToArray());

        // Un perfil dañado en disco se ignora en el listado
        Directory.CreateDirectory(Path.Combine(store.Root, "roto"));
        File.WriteAllText(Path.Combine(store.Root, "roto", "profile.json"), "{ no es json");
        Assert.Equal(2, store.LoadAll().Count);

        store.Delete(p.Id);
        Assert.Null(store.Find(p.Id));
        Assert.Single(store.LoadAll());
        Assert.Throws<BrandStudioException>(() => store.Find("../x"));
    }

    [Fact]
    public void Import_SameIdTwice_CreatesCopyInsteadOfOverwriting()
    {
        var store = new ProfileStore(_dir.Sub("store"));
        var p = SampleProfile(_dir.Path);
        var pkg = _dir.File("c.pbbrand");
        ProfileStore.Export(p, pkg);
        var a = store.Import(pkg);
        var b = store.Import(pkg);
        Assert.Equal(p.Id, a.Id);
        Assert.NotEqual(a.Id, b.Id);
        Assert.Equal(2, store.LoadAll().Count);
    }

    [Fact]
    public void AddLogo_DeduplicatesFileNames_AndRejectsInvalidImages()
    {
        var p = new BrandProfile { ClientName = "x" };
        var f = _dir.File("logo.png");
        File.WriteAllBytes(f, TestImages.SolidPng(4, 4, 1, 2, 3));
        ProfileStore.AddLogo(p, f);
        ProfileStore.AddLogo(p, f);
        Assert.Equal(["logo.png", "logo_2.png"], p.Logos.Select(l => l.FileName).ToArray());
        Assert.Equal(p.Logos[0].Id, p.PrimaryLogoId);

        var bad = _dir.File("falso.png");
        File.WriteAllText(bad, "no soy una imagen");
        Assert.Equal(ErrorCode.InvalidImage, Assert.Throws<BrandStudioException>(() => ProfileStore.AddLogo(p, bad)).Code);
        var gif = _dir.File("anim.gif");
        File.WriteAllBytes(gif, TestImages.Gif(4, 4));
        Assert.Equal(ErrorCode.InvalidImage, Assert.Throws<BrandStudioException>(() => ProfileStore.AddLogo(p, gif)).Code);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(99)]
    public void UnsupportedSchemaVersion_IsRejected(int version)
    {
        var json = JsonSerializer.Serialize(new BrandProfile { ClientName = "x", SchemaVersion = version }, ProfileJson.Options);
        var ex = Assert.Throws<BrandStudioException>(() => ProfileStore.Parse(json));
        Assert.Equal(ErrorCode.InvalidProfile, ex.Code);
        Assert.Contains(version.ToString(), ex.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{"schemaVersion":1,"clientName":""}""")]
    [InlineData("""{"schemaVersion":1,"clientName":"x","id":"../../evil"}""")]
    [InlineData("""{"schemaVersion":1,"clientName":"x","colorMappings":[{"source":"#zz","target":"#000"}]}""")]
    [InlineData("""{"schemaVersion":1,"clientName":"x","protectedColors":["azul"]}""")]
    [InlineData("""{"schemaVersion":1,"clientName":"x","themeJson":"{\"dataColors\":5}"}""")]
    [InlineData("""{"schemaVersion":1,"clientName":"x","colorMethod":"Telepatia"}""")]
    [InlineData("""{"schemaVersion":"uno","clientName":"x"}""")]
    public void MalformedProfileJson_IsRejectedWithDomainError(string json)
    {
        var ex = Assert.Throws<BrandStudioException>(() => ProfileStore.Parse(json));
        Assert.True(ex.Code is ErrorCode.InvalidProfile or ErrorCode.CorruptFile, ex.Code.ToString());
    }

    [Fact]
    public void ToConfiguration_TranslatesExceptionsAndRules()
    {
        var pbix = S.WritePbix(_dir.File("r.pbix"));
        var a = Fakes.Analyze(pbix);
        var p = SampleProfile(_dir.Path);
        var cfg = p.ToConfiguration(a);
        Assert.Contains("p2", cfg.Scope.ExcludedPages);
        Assert.Contains("#E81123", cfg.ProtectedColors);
        Assert.Single(cfg.ColorMappings);
        Assert.Single(cfg.TextRules);
        var img = Assert.Single(cfg.Images);
        Assert.Equal(S.LogoName, img.ResourceName);
        Assert.Equal(p.Logos[0].Data, img.NewImage);
    }
}
