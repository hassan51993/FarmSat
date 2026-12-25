using System.Globalization;
using System.Xml.Linq;

namespace FarmSat.Core.Radar;

/// <summary>
/// The sigma-nought calibration table of a Sentinel-1 GRD band (the calibration-*.xml annotation):
/// sigma0 = DN² / A², with A interpolated in line and pixel between the stored vectors.
/// </summary>
public sealed class CalibrationLut
{
    private readonly (int Line, int[] Pixels, double[] Values)[] _vectors;

    private CalibrationLut((int, int[], double[])[] vectors) => _vectors = vectors;

    public static CalibrationLut Parse(string xml)
    {
        var doc = XDocument.Parse(xml);
        var vectors = doc.Descendants("calibrationVector").Select(v =>
        {
            int line = int.Parse(v.Element("line")!.Value, CultureInfo.InvariantCulture);
            int[] pixels = Split(v.Element("pixel")!.Value).Select(s => int.Parse(s, CultureInfo.InvariantCulture)).ToArray();
            double[] values = Split(v.Element("sigmaNought")!.Value).Select(s => double.Parse(s, CultureInfo.InvariantCulture)).ToArray();
            if (pixels.Length != values.Length || pixels.Length == 0) throw new InvalidDataException("A calibration vector has mismatched lists.");
            return (line, pixels, values);
        }).OrderBy(v => v.line).ToArray();
        if (vectors.Length == 0) throw new InvalidDataException("No calibration vectors found.");
        return new CalibrationLut(vectors);
    }

    private static string[] Split(string s) => s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    public double SigmaNought(double line, double pixel)
    {
        int hi = Array.FindIndex(_vectors, v => v.Line >= line);
        if (hi <= 0) return AlongPixel(_vectors[hi < 0 ? ^1 : 0], pixel);
        var a = _vectors[hi - 1];
        var b = _vectors[hi];
        double t = (line - a.Line) / (double)(b.Line - a.Line);
        return AlongPixel(a, pixel) * (1 - t) + AlongPixel(b, pixel) * t;
    }

    private static double AlongPixel((int Line, int[] Pixels, double[] Values) v, double pixel)
    {
        int hi = Array.FindIndex(v.Pixels, p => p >= pixel);
        if (hi <= 0) return v.Values[hi < 0 ? ^1 : 0];
        double t = (pixel - v.Pixels[hi - 1]) / (v.Pixels[hi] - v.Pixels[hi - 1]);
        return v.Values[hi - 1] * (1 - t) + v.Values[hi] * t;
    }

    /// <summary>Backscatter in decibels from a digital number, or NaN for no data.</summary>
    public double ToDb(ushort dn, double line, double pixel)
    {
        if (dn == 0) return double.NaN;
        double a = SigmaNought(line, pixel);
        return 10 * Math.Log10((double)dn * dn / (a * a));
    }
}
