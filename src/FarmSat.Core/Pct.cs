using System.Globalization;

namespace FarmSat.Core;

public static class Pct
{
    /// <summary>0.234 -> "23%", the same in every culture.</summary>
    public static string Of(double share) => Math.Round(share * 100).ToString(CultureInfo.InvariantCulture) + "%";
}
