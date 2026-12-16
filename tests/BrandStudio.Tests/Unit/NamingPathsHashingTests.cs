using System.Text;
using BrandStudio.Core.Common;
using BrandStudio.Core.Processing;
using BrandStudio.Tests.Support;
using Xunit;

namespace BrandStudio.Tests.Unit;

public class OutputNamingTests
{
    private static readonly DateTime When = new(2026, 3, 9, 7, 5, 0);

    [Theory]
    [InlineData("{informe}_{cliente}", "Informe_SLA_Original.pbix", "ClienteA", "Informe_SLA_ClienteA.pbix")]
    [InlineData("{informe}_{cliente}", "Informe_SLA.pbix", "Cliente B", "Informe_SLA_Cliente_B.pbix")]
    [InlineData("{informe}_{cliente}_{fecha}_{hora}_{version}", "Ventas-original.pbix", "Acme", "Ventas_Acme_2026-03-09_0705_v3.pbix")]
    [InlineData("{INFORME} - {Perfil}", "Ventas.pbix", "Acme", "Ventas - Perfil_Oro.pbix")]
    [InlineData("{informe}_{cliente}", "Ventas.pbix", "", "Ventas.pbix")]          // cliente vacío: el marcador no aporta nada
    [InlineData("{informe}_{cliente}", "Ventas.pbix", "Cliente A, S.L.", "Ventas_Cliente_A_S.L.pbix")]
    [InlineData("{informe}__{cliente}", "Ventas.pbix", "Acme", "Ventas_Acme.pbix")]  // separadores repetidos colapsados
    [InlineData("", "Ventas.pbix", "Acme", "Ventas_Acme.pbix")]                      // patrón vacío → predeterminado
    [InlineData("{informe}_{cliente}", "Ventas.pbix", "A/B:C*D?", "Ventas_A_B_C_D.pbix")]
    [InlineData("{cliente}", "Ventas.pbix", "CON", "_CON.pbix")]                     // nombre reservado de Windows
    [InlineData("{informe}: {cliente}", "Ventas.pbix", "Acme", "Ventas_ Acme.pbix")] // carácter no válido en el patrón
    public void Build_ReplacesTokensAndSanitizes(string pattern, string source, string client, string expected) =>
        Assert.Equal(expected, OutputNaming.Build(pattern, Path.Combine(@"C:\in", source), client, "Perfil Oro", When, 3));

    [Fact]
    public void Build_LimitsLength_AndAlwaysProducesPbix()
    {
        var name = OutputNaming.Build("{informe}_{cliente}", @"C:\in\R.pbix", new string('x', 400), when: When);
        Assert.EndsWith(".pbix", name);
        Assert.True(name.Length <= 155);
        Assert.True(name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0);
    }

    [Fact]
    public void Build_PreservesUnicodeAndSpecialCharacters()
    {
        Assert.Equal("Ñandú & Co (copia) #1_Café_Olé.pbix", OutputNaming.Build("{informe}_{cliente}", @"C:\in\Ñandú & Co (copia) #1.pbix", "Café Olé", when: When));
    }

    [Fact]
    public void DuplicateNames_AreResolvedWithoutOverwriting()
    {
        using var d = new TempDir("naming");
        var name = OutputNaming.Build("{informe}_{cliente}", @"C:\in\Ventas.pbix", "Acme", when: When);
        var p1 = d.File(name);
        Assert.Equal(p1, PathSafety.MakeUnique(p1));
        File.WriteAllText(p1, "x");
        var p2 = PathSafety.MakeUnique(p1);
        Assert.Equal(d.File("Ventas_Acme (2).pbix"), p2);
        File.WriteAllText(p2, "y");
        Assert.Equal(d.File("Ventas_Acme (3).pbix"), PathSafety.MakeUnique(p1));
        Directory.CreateDirectory(d.File("Ventas_Acme (3).pbix"));
        Assert.Equal(d.File("Ventas_Acme (4).pbix"), PathSafety.MakeUnique(p1));
        Assert.Equal("x", File.ReadAllText(p1));
    }
}

public class PathSafetyTests
{
    [Theory]
    [InlineData("Report/definition/report.json")]
    [InlineData("StaticResources/RegisteredResources/logo.png")]
    [InlineData("a/b/c.d.e")]
    [InlineData("...dots")]
    [InlineData("Ñandú & Co (copia) #1.pbix")]
    public void SafeRelativePaths(string p) => Assert.True(PathSafety.IsSafeRelativePath(p));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("../evil.txt")]
    [InlineData("Report/../../evil.txt")]
    [InlineData(@"Report\..\..\evil.txt")]
    [InlineData("..")]
    [InlineData("/etc/passwd")]
    [InlineData(@"\Windows\win.ini")]
    [InlineData(@"C:\Windows\win.ini")]
    [InlineData("C:/Windows/win.ini")]
    [InlineData("file:evil")]
    [InlineData("Report/CON")]
    [InlineData("nul.txt")]
    [InlineData("a/LPT1.json")]
    [InlineData("a\0b")]
    public void UnsafeRelativePaths(string p) => Assert.False(PathSafety.IsSafeRelativePath(p));

    [Fact]
    public void CombineSafe_StaysInsideBase_OrThrows()
    {
        using var d = new TempDir("ps");
        var ok = PathSafety.CombineSafe(d.Path, "a/b/c.json");
        Assert.StartsWith(Path.GetFullPath(d.Path) + Path.DirectorySeparatorChar, ok);
        Assert.EndsWith(Path.Combine("a", "b", "c.json"), ok);
        foreach (var bad in new[] { "../x", "a/../../x", @"..\x", "C:/x", "/x" })
        {
            var ex = Assert.Throws<BrandStudioException>(() => PathSafety.CombineSafe(d.Path, bad));
            Assert.Equal(ErrorCode.UnsafeContent, ex.Code);
        }
    }

    [Theory]
    [InlineData("Informe:Q1?", "Informe_Q1_")]
    [InlineData("  .oculto.  ", "oculto")]
    [InlineData("", "Informe")]
    [InlineData("...", "Informe")]
    [InlineData("aux", "_aux")]
    [InlineData("COM1.pbix", "_COM1.pbix")]
    [InlineData("a<b>c|d\"e", "a_b_c_d_e")]
    public void SanitizeFileName(string input, string expected) => Assert.Equal(expected, PathSafety.SanitizeFileName(input));

    [Fact]
    public void SanitizeFileName_TruncatesLongNames()
    {
        Assert.Equal(150, PathSafety.SanitizeFileName(new string('a', 300)).Length);
    }
}

public class HashingTests
{
    [Fact]
    public void Sha256_KnownVectors()
    {
        Assert.Equal("BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD", Hashing.Sha256("abc"u8));
        Assert.Equal("E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855", Hashing.Sha256([]));
    }

    [Fact]
    public void Sha256File_MatchesInMemoryAndStream()
    {
        using var d = new TempDir("hash");
        var data = new byte[3 * 1024 * 1024 + 17];
        new Random(5).NextBytes(data);
        var f = d.File("blob.bin");
        File.WriteAllBytes(f, data);
        var expected = Hashing.Sha256(data);
        Assert.Equal(expected, Hashing.Sha256File(f));
        using var s = File.OpenRead(f);
        Assert.Equal(expected, Hashing.Sha256Stream(s));
        data[^1] ^= 1;
        Assert.NotEqual(expected, Hashing.Sha256(data));
    }

    [Fact]
    public void Sha256File_AllowsConcurrentReaders()
    {
        using var d = new TempDir("hash");
        var f = d.File("r.bin");
        File.WriteAllText(f, "hola");
        using var reader = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read);
        Assert.Equal(Hashing.Sha256(Encoding.UTF8.GetBytes("hola")), Hashing.Sha256File(f));
    }

    [Fact]
    public void Crc32_KnownVector()
    {
        Assert.Equal(0xCBF43926u, Crc32.Compute("123456789"u8));
        Assert.Equal(0u, Crc32.Compute([]));
    }
}
