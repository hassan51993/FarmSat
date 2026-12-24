namespace FarmSat.Core.Geo;

/// <summary>
/// WGS84 Transverse Mercator (UTM) using the Krüger series (accurate to well under 1 mm inside a zone,
/// and still sub-metre a few degrees outside it, which is enough for 10 m pixels).
/// </summary>
public static class Utm
{
    private const double A = 6378137.0;
    private const double F = 1 / 298.257223563;
    private const double K0 = 0.9996;
    private const double E0 = 500000.0;

    private static readonly double N = F / (2 - F);
    private static readonly double ARect = A / (1 + N) * (1 + N * N / 4 + Math.Pow(N, 4) / 64);
    private static readonly double[] Alpha =
    {
        N / 2 - 2.0 / 3 * N * N + 5.0 / 16 * N * N * N,
        13.0 / 48 * N * N - 3.0 / 5 * N * N * N,
        61.0 / 240 * N * N * N,
    };
    private static readonly double[] Beta =
    {
        N / 2 - 2.0 / 3 * N * N + 37.0 / 96 * N * N * N,
        1.0 / 48 * N * N + 1.0 / 15 * N * N * N,
        17.0 / 480 * N * N * N,
    };
    private static readonly double[] Delta =
    {
        2 * N - 2.0 / 3 * N * N - 2 * N * N * N,
        7.0 / 3 * N * N - 8.0 / 5 * N * N * N,
        56.0 / 15 * N * N * N,
    };

    public static int ZoneFor(double lon) => Math.Clamp((int)Math.Floor((lon + 180) / 6) + 1, 1, 60);

    public static double CentralMeridian(int zone) => -183 + 6 * zone;

    /// <summary>EPSG code of the UTM zone: 326zz north, 327zz south.</summary>
    public static int Epsg(int zone, bool north) => (north ? 32600 : 32700) + zone;

    public static bool TryParseEpsg(int epsg, out int zone, out bool north)
    {
        zone = epsg % 100;
        north = epsg / 100 == 326;
        return (epsg / 100 == 326 || epsg / 100 == 327) && zone is >= 1 and <= 60;
    }

    public static (double Easting, double Northing) Forward(GeoPoint p, int zone, bool north)
    {
        double phi = p.Lat * Math.PI / 180;
        double lambda = (p.Lon - CentralMeridian(zone)) * Math.PI / 180;
        double c = 2 * Math.Sqrt(N) / (1 + N);
        double sinPhi = Math.Sin(phi);
        double t = Math.Sinh(Math.Atanh(sinPhi) - c * Math.Atanh(c * sinPhi));
        double xiP = Math.Atan2(t, Math.Cos(lambda));
        double etaP = Math.Atanh(Math.Sin(lambda) / Math.Sqrt(1 + t * t));

        double xi = xiP, eta = etaP;
        for (int j = 1; j <= 3; j++)
        {
            xi += Alpha[j - 1] * Math.Sin(2 * j * xiP) * Math.Cosh(2 * j * etaP);
            eta += Alpha[j - 1] * Math.Cos(2 * j * xiP) * Math.Sinh(2 * j * etaP);
        }

        double easting = E0 + K0 * ARect * eta;
        double northing = (north ? 0 : 10_000_000.0) + K0 * ARect * xi;
        return (easting, northing);
    }

    public static GeoPoint Inverse(double easting, double northing, int zone, bool north)
    {
        double xi = (northing - (north ? 0 : 10_000_000.0)) / (K0 * ARect);
        double eta = (easting - E0) / (K0 * ARect);
        double xiP = xi, etaP = eta;
        for (int j = 1; j <= 3; j++)
        {
            xiP -= Beta[j - 1] * Math.Sin(2 * j * xi) * Math.Cosh(2 * j * eta);
            etaP -= Beta[j - 1] * Math.Cos(2 * j * xi) * Math.Sinh(2 * j * eta);
        }

        double chi = Math.Asin(Math.Sin(xiP) / Math.Cosh(etaP));
        double phi = chi;
        for (int j = 1; j <= 3; j++) phi += Delta[j - 1] * Math.Sin(2 * j * chi);
        double lambda = Math.Atan2(Math.Sinh(etaP), Math.Cos(xiP));
        return new GeoPoint(CentralMeridian(zone) + lambda * 180 / Math.PI, phi * 180 / Math.PI);
    }
}
