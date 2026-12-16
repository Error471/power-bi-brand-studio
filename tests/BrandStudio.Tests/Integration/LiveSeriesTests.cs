using System.Text;
using BrandStudio.Core.ColorEngine;
using BrandStudio.Tests.Support;
using Xunit;
using S = BrandStudio.Tests.Support.SyntheticReport;

namespace BrandStudio.Tests.Integration;

/// <summary>
/// Formatos de series cuyo campo ya no está en el visual: se conservan en el archivo pero no se ven, así que no cuentan
/// para el principal y el secundario.
/// </summary>
public sealed class LiveSeriesTests : IDisposable
{
    private readonly TempDir _dir = new("live");
    public void Dispose() => _dir.Dispose();

    private static string DataSel(string property, string value) =>
        "{\"data\":[{\"scopeId\":{\"Comparison\":{\"ComparisonKind\":0,\"Left\":{\"Column\":{\"Expression\":{\"SourceRef\":{\"Entity\":\"T\"}},\"Property\":\"" + property
        + "\"}},\"Right\":{\"Literal\":{\"Value\":\"'" + value + "'\"}}}}}]}";

    private static string Fill(string hex, string? selector) =>
        "{\"properties\":{\"fill\":{\"solid\":{\"color\":{\"expr\":{\"Literal\":{\"Value\":\"'" + hex + "'\"}}}}}}"
        + (selector is null ? "" : ",\"selector\":" + selector) + "}";

    [Fact]
    public void SeriesOfFieldsNoLongerInTheVisual_AreNotLive_AndDoNotDecideTheRoles()
    {
        var path = S.WritePbix(_dir.File("live.pbix"), files =>
        {
            for (var i = 0; i < 3; i++)
            {
                // Campo actual «Estado»; formatos antiguos de «Prioridad», que ya no está en la consulta, en marrón oscuro
                const string query = "{\"queryState\":{\"Category\":{\"projections\":[{\"field\":{\"Column\":{\"Expression\":{\"SourceRef\":{\"Entity\":\"T\"}},\"Property\":\"Estado\"}},\"queryRef\":\"T.Estado\"}]}}}";
                var dataPoints = string.Join(",", Fill("#FE5B00", DataSel("Estado", "Abierto")), Fill("#FFBD99", DataSel("Estado", "Cerrado")),
                    Fill("#3B1F14", DataSel("Prioridad", "Alta")), Fill("#3B1F14", DataSel("Prioridad", "Baja")));
                var json = "{\"name\":\"lv" + i + "\",\"position\":{\"x\":0,\"y\":0,\"z\":0,\"width\":300,\"height\":200},"
                    + "\"visual\":{\"visualType\":\"clusteredColumnChart\",\"query\":" + query + ",\"objects\":{\"dataPoint\":[" + dataPoints + "]}}}";
                files[$"definition/pages/p2/visuals/lv{i}/visual.json"] = Encoding.UTF8.GetBytes(json);
            }
        });
        var a = Fakes.Analyze(path);
        var dark = a.Colors.Where(o => o.Color?.Hex == "#3B1F14" && o.Location.VisualId!.StartsWith("lv")).ToList();
        Assert.Equal(6, dark.Count);
        Assert.All(dark, o => Assert.False(o.IsLiveSeries));
        Assert.All(a.Colors.Where(o => o.Location.VisualId?.StartsWith("lv") == true && o.Color?.Hex != "#3B1F14"), o => Assert.True(o.IsLiveSeries));
        var darkEntry = a.Inventory.Single(e => e.Hex == "#3B1F14");
        Assert.Equal(0, darkEntry.DataVisualCount);
        Assert.Equal(6, darkEntry.HiddenSeriesCount);
        Assert.DoesNotContain(darkEntry.Role, new[] { ColorRole.Primary, ColorRole.Secondary });
        Assert.Equal(3, a.Inventory.Single(e => e.Hex == "#FFBD99").DataVisualCount);
    }
}
