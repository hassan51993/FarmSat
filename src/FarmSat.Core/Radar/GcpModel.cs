namespace FarmSat.Core.Radar;

/// <summary>
/// Maps longitude/latitude to pixel and line of an image in its own (radar) geometry, from the ground control points
/// stored in its ModelTiepoint tag. A second-order polynomial is fitted to the points nearest the area of interest,
/// which is accurate to well under a pixel over a field-sized area.
/// </summary>
public sealed class GcpModel
{
    private readonly double[] _pixel, _line;
    private readonly double _lon0, _lat0;

    private GcpModel(double[] pixel, double[] line, double lon0, double lat0) => (_pixel, _line, _lon0, _lat0) = (pixel, line, lon0, lat0);

    /// <param name="tiepoints">(pixel, line, 0, lon, lat, height) per point, as in the TIFF tag.</param>
    public static GcpModel Fit(IReadOnlyList<double> tiepoints, double lon0, double lat0, int nearest = 16)
    {
        if (tiepoints.Count < 6 * 6 || tiepoints.Count % 6 != 0)
            throw new InvalidDataException("The image has too few ground control points for radar geolocation.");
        var pts = Enumerable.Range(0, tiepoints.Count / 6)
            .Select(k => (P: tiepoints[k * 6], L: tiepoints[k * 6 + 1], X: tiepoints[k * 6 + 3] - lon0, Y: tiepoints[k * 6 + 4] - lat0))
            .OrderBy(p => p.X * p.X + p.Y * p.Y)
            .Take(Math.Max(6, nearest))
            .ToList();
        var rows = pts.Select(p => Terms(p.X, p.Y)).ToArray();
        return new GcpModel(Solve(rows, pts.Select(p => p.P).ToArray()), Solve(rows, pts.Select(p => p.L).ToArray()), lon0, lat0);
    }

    public (double Pixel, double Line) ToImage(double lon, double lat)
    {
        var t = Terms(lon - _lon0, lat - _lat0);
        double p = 0, l = 0;
        for (int i = 0; i < t.Length; i++) { p += _pixel[i] * t[i]; l += _line[i] * t[i]; }
        return (p, l);
    }

    private static double[] Terms(double x, double y) => [1, x, y, x * x, x * y, y * y];

    // Least squares through the normal equations, solved by Gaussian elimination with partial pivoting.
    private static double[] Solve(double[][] a, double[] b)
    {
        int n = a[0].Length;
        var m = new double[n, n + 1];
        for (int r = 0; r < a.Length; r++)
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < n; j++) m[i, j] += a[r][i] * a[r][j];
                m[i, n] += a[r][i] * b[r];
            }
        for (int c = 0; c < n; c++)
        {
            int piv = c;
            for (int r = c + 1; r < n; r++) if (Math.Abs(m[r, c]) > Math.Abs(m[piv, c])) piv = r;
            if (Math.Abs(m[piv, c]) < 1e-30) throw new InvalidDataException("The ground control points do not fit a surface.");
            for (int j = 0; j <= n; j++) (m[c, j], m[piv, j]) = (m[piv, j], m[c, j]);
            for (int r = 0; r < n; r++)
            {
                if (r == c) continue;
                double f = m[r, c] / m[c, c];
                for (int j = c; j <= n; j++) m[r, j] -= f * m[c, j];
            }
        }
        var x = new double[n];
        for (int i = 0; i < n; i++) x[i] = m[i, n] / m[i, i];
        return x;
    }
}
