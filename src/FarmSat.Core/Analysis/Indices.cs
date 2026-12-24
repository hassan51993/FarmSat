namespace FarmSat.Core.Analysis;

public enum VegetationIndex { Ndvi, Savi }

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

/// <summary>Colour ramp from red (no vegetation) through yellow to green (dense vegetation).</summary>
public static class ColorRamp
{
    private static readonly (double v, byte r, byte g, byte b)[] Stops =
    [
        (0.00, 165, 0, 38),
        (0.15, 244, 109, 67),
        (0.30, 254, 224, 139),
        (0.45, 166, 217, 106),
        (0.60, 26, 152, 80),
        (0.80, 0, 104, 55),
    ];

    public static (byte R, byte G, byte B) For(double v)
    {
        if (double.IsNaN(v)) return (128, 128, 128);
        if (v <= Stops[0].v) return (Stops[0].r, Stops[0].g, Stops[0].b);
        for (int i = 1; i < Stops.Length; i++)
        {
            if (v <= Stops[i].v)
            {
                var a = Stops[i - 1]; var b = Stops[i];
                double t = (v - a.v) / (b.v - a.v);
                return ((byte)(a.r + (b.r - a.r) * t), (byte)(a.g + (b.g - a.g) * t), (byte)(a.b + (b.b - a.b) * t));
            }
        }
        var last = Stops[^1];
        return (last.r, last.g, last.b);
    }

    public static IReadOnlyList<(double Value, string Hex)> LegendStops =>
        Stops.Select(s => (s.v, $"#{s.r:x2}{s.g:x2}{s.b:x2}")).ToList();
}
