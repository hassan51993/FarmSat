namespace FarmSat.Core.Geo;

/// <summary>The MGRS 100 km square of a point, which is how Sentinel-2 names its tiles (e.g. 36RUQ).</summary>
public readonly record struct MgrsTile(int Zone, char Band, string Square)
{
    public override string ToString() => $"{Zone}{Band}{Square}";
}

public static class Mgrs
{
    private const string Bands = "CDEFGHJKLMNPQRSTUVWX";
    private const string RowLetters = "ABCDEFGHJKLMNPQRSTUV";
    private static readonly string[] ColumnSets = { "STUVWXYZ", "ABCDEFGH", "JKLMNPQR" };

    public static MgrsTile TileFor(GeoPoint p)
    {
        if (p.Lat is < -80 or > 84) throw new ArgumentOutOfRangeException(nameof(p), "MGRS tiles only cover latitudes -80 to 84.");
        int zone = Utm.ZoneFor(p.Lon);
        bool north = p.Lat >= 0;
        var (e, n) = Utm.Forward(p, zone, north);

        int bandIndex = Math.Min((int)Math.Floor((p.Lat + 80) / 8), Bands.Length - 1);
        char band = Bands[bandIndex];

        string columns = ColumnSets[zone % 3];
        int col = (int)Math.Floor(e / 100_000) - 1;
        col = Math.Clamp(col, 0, columns.Length - 1);

        int row = (int)Math.Floor(n / 100_000) % 20;
        if (zone % 2 == 0) row = (row + 5) % 20;

        return new MgrsTile(zone, band, $"{columns[col]}{RowLetters[row]}");
    }
}
