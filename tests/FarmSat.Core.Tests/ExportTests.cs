using System.IO.Compression;
using FarmSat.Core.Analysis;
using FarmSat.Core.Geo;
using FarmSat.Core.Raster;
using FarmSat.Core.Reports;
using FarmSat.Core.Sources;

namespace FarmSat.Core.Tests;

public class ExportTests
{
    private static readonly Field Pivot = Field.Circle(Samples.PivotCenter, Samples.PivotRadius, "sample, pivot");
    private static readonly DateOnly To = new(2026, 12, 24);

    [Fact]
    public async Task The_zip_holds_every_file_for_other_tools()
    {
        var readers = new RangeReaderFactory(new HttpClient());
        var r = await new FieldAnalyzer(new DemoImageSource(readers, To), readers).AnalyzeAsync(Pivot, new AnalysisOptions { To = To });
        using var zip = new ZipArchive(new MemoryStream(ReportWriter.ExportZip(r, Pivot)));
        var names = zip.Entries.Select(e => e.FullName).ToHashSet();
        foreach (var n in new[] { "ndvi.tif", "zones.tif", "ndvi.png", "zones.png", "truecolor.png", "report.json", "summary.csv", "field.geojson", "README.txt" })
            Assert.Contains(n, names);

        string Text(string name) { using var s = new StreamReader(zip.GetEntry(name)!.Open()); return s.ReadToEnd(); }
        var csv = Text("summary.csv").Trim().Split('\n');
        Assert.Equal(2, csv.Length);
        Assert.StartsWith("name,area_ha,image_date", csv[0]);
        Assert.StartsWith("\"sample, pivot\",", csv[1]); // a comma in the name is quoted
        Assert.Equal(csv[0].Split(',').Length, csv[1].Replace("\"sample, pivot\"", "x").Split(',').Length);
        Assert.Contains("\"Feature\"", Text("field.geojson"));
        Assert.Contains(ReportWriter.AttributionFor(r).TrimEnd('.'), Text("README.txt"));
        Assert.Contains("zones.tif", Text("README.txt"));
    }
}
