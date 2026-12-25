namespace FarmSat.Core.Analysis;

public enum VegetationIndex { Ndvi, Savi, Ndmi, Ndwi }

public static class Indices
{
    /// <summary>NDVI = (NIR - Red) / (NIR + Red), from surface reflectance (0..1).</summary>
    public static double Ndvi(double red, double nir)
    {
        double d = nir + red;
        return d <= 0 ? double.NaN : (nir - red) / d;
    }

    /// <summary>SAVI = (1 + L)(NIR - Red) / (NIR + Red + L), L = 0.5. Better than NDVI on bright, sparse desert soil.</summary>
    public static double Savi(double red, double nir, double l = 0.5)
    {
        double d = nir + red + l;
        return d <= 0 ? double.NaN : (1 + l) * (nir - red) / d;
    }

    /// <summary>NDWI = (Green - NIR) / (Green + NIR) (McFeeters): above about 0.2 is open water; crops and soil are below 0.</summary>
    public static double Ndwi(double green, double nir)
    {
        double d = green + nir;
        return d <= 0 ? double.NaN : (green - nir) / d;
    }

    /// <summary>Above this NDWI a pixel counts as open water. Kept high so wet soil and young crop do not count.</summary>
    public const double WaterThreshold = 0.2;

    /// <summary>NDMI = (NIR - SWIR1) / (NIR + SWIR1): water in the leaves. Low or negative means dry soil or a thirsty crop.</summary>
    public static double Ndmi(double nir, double swir)
    {
        double d = nir + swir;
        return d <= 0 ? double.NaN : (nir - swir) / d;
    }

    /// <summary>Sentinel-2 Scene Classification values that hide the ground: no data, defective, cloud shadow, clouds, cirrus, snow.</summary>
    public static bool IsSclInvalid(ushort scl) => scl is 0 or 1 or 3 or 8 or 9 or 10 or 11;

    public static bool IsSclCloud(ushort scl) => scl is 3 or 8 or 9 or 10;
}

/// <summary>Health classes, tuned for reclaimed desert land where bare sand reads close to 0.1.</summary>
public sealed record HealthClass(string Key, string LabelAr, string LabelEn, double MinNdvi, double MaxNdvi, string Color);

public static class HealthClasses
{
    public static readonly IReadOnlyList<HealthClass> All =
    [
        new("bare", "رمل أو تربة مكشوفة", "Bare soil / sand", double.NegativeInfinity, 0.15, "#b35806"),
        new("weak", "زرع ضعيف", "Weak vegetation", 0.15, 0.30, "#f1a340"),
        new("moderate", "زرع متوسط", "Moderate vegetation", 0.30, 0.50, "#a6d96a"),
        new("healthy", "زرع كويس", "Healthy vegetation", 0.50, double.PositiveInfinity, "#1a9850"),
    ];

    public static HealthClass For(double ndvi) => All.First(c => ndvi < c.MaxNdvi);
}

/// <summary>A colour ramp: straight lines between colour stops.</summary>
public sealed class Ramp((double v, byte r, byte g, byte b)[] stops)
{
    public (byte R, byte G, byte B) For(double v)
    {
        if (double.IsNaN(v)) return (128, 128, 128);
        if (v <= stops[0].v) return (stops[0].r, stops[0].g, stops[0].b);
        for (int i = 1; i < stops.Length; i++)
        {
            if (v <= stops[i].v)
            {
                var a = stops[i - 1]; var b = stops[i];
                double t = (v - a.v) / (b.v - a.v);
                return ((byte)(a.r + (b.r - a.r) * t), (byte)(a.g + (b.g - a.g) * t), (byte)(a.b + (b.b - a.b) * t));
            }
        }
        var last = stops[^1];
        return (last.r, last.g, last.b);
    }

    public IReadOnlyList<(double Value, string Hex)> LegendStops =>
        stops.Select(s => (s.v, $"#{s.r:x2}{s.g:x2}{s.b:x2}")).ToList();
}

/// <summary>Colour ramps: vegetation (NDVI, SAVI) from red through yellow to green, moisture (NDMI) from brown to blue-green.</summary>
public static class ColorRamp
{
    public static readonly Ramp Vegetation = new(
    [
        (0.00, 165, 0, 38),
        (0.15, 244, 109, 67),
        (0.30, 254, 224, 139),
        (0.45, 166, 217, 106),
        (0.60, 26, 152, 80),
        (0.80, 0, 104, 55),
    ]);

    /// <summary>NDMI: dry soil and stressed crop are brown (below 0), well-watered canopy is blue-green (0.4 and up).</summary>
    public static readonly Ramp Moisture = new(
    [
        (-0.40, 140, 81, 10),
        (-0.15, 216, 179, 101),
        (0.00, 246, 232, 195),
        (0.15, 199, 234, 229),
        (0.30, 90, 180, 172),
        (0.50, 1, 102, 94),
    ]);

    /// <summary>NDWI: land is a pale sand colour, open water is blue (0.2 and up), so the water stands out.</summary>
    public static readonly Ramp Water = new(
    [
        (-0.60, 236, 230, 214),
        (0.00, 222, 235, 247),
        (0.20, 107, 174, 214),
        (0.50, 8, 69, 148),
    ]);

    public static (byte R, byte G, byte B) For(double v) => Vegetation.For(v);

    public static IReadOnlyList<(double Value, string Hex)> LegendStops => Vegetation.LegendStops;
}
