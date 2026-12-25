namespace FarmSat.Core.Analysis;

public sealed record TrendOptions
{
    /// <summary>How many days back the trend covers.</summary>
    public int Days { get; init; } = 180;
    /// <summary>Last day of the window (default: today, UTC).</summary>
    public DateOnly? To { get; init; }
    /// <summary>Images with more of the field under cloud than this are skipped (0..1).</summary>
    public double MaxFieldCloud { get; init; } = 0.3;
    /// <summary>Scenes over this cloud cover (whole tile, %) are skipped without reading them.</summary>
    public double MaxSceneCloud { get; init; } = 95;
    /// <summary>At most this many dates are read; with more, they are spread evenly over the window.</summary>
    public int MaxScenesToRead { get; init; } = 36;
    public double PixelMeters { get; init; } = 10;
    public int MaxImageSide { get; init; } = 600;
    public int Parallelism { get; init; } = 4;
    /// <summary>Also read the 20 m SWIR band for moisture (NDMI). One more small download per image.</summary>
    public bool IncludeMoisture { get; init; } = true;
    /// <summary>Also read the green band for open water (NDWI) in each image.</summary>
    public bool IncludeWater { get; init; } = true;
    public AlertThresholds Alerts { get; init; } = new();
}

/// <summary>When a health alert fires. The defaults are deliberately simple; tune them per crop.</summary>
public sealed record AlertThresholds
{
    /// <summary>Median NDVI fall from the previous clear image that raises an alert.</summary>
    public double NdviDrop { get; init; } = 0.10;
    /// <summary>Median NDVI fall that makes the alert "high".</summary>
    public double NdviDropHigh { get; init; } = 0.20;
    /// <summary>Rise in the share of the field that is weak or bare (0..1) that raises an alert.</summary>
    public double LowShareRise { get; init; } = 0.10;
    /// <summary>Fall below the best median of the previous <see cref="PeakWindowDays"/> days that raises an alert.</summary>
    public double BelowPeak { get; init; } = 0.15;
    public int PeakWindowDays { get; init; } = 45;
    /// <summary>Median NDMI (moisture) fall from the previous clear image that raises an alert.</summary>
    public double NdmiDrop { get; init; } = 0.10;
    /// <summary>Change in the share of the field under open water (0..1) that raises an alert, up or down.</summary>
    public double WaterChange { get; init; } = 0.05;
    /// <summary>No clear image for this many days raises an information note.</summary>
    public int StaleDays { get; init; } = 20;
}

/// <summary>One clear image in the trend.</summary>
public sealed record TrendPoint(
    DateOnly Date,
    string SceneId,
    double NdviMedian,
    double NdviMean,
    double NdviP10,
    double NdviP90,
    double SaviMedian,
    /// <summary>Share of the field that is weak or bare (NDVI under 0.30).</summary>
    double LowShare,
    double ValidFraction,
    double FieldCloudFraction,
    /// <summary>Moisture (NDMI) median and spread; missing when the image has no SWIR band.</summary>
    double? NdmiMedian = null,
    double? NdmiP10 = null,
    double? NdmiP90 = null,
    /// <summary>Share of the clear field under open water (NDWI above 0.2); missing without a green band.</summary>
    double? WaterShare = null);

public sealed record HealthAlert(string Kind, string Severity, DateOnly Date, string MessageAr, string MessageEn, double? Value);

public sealed record TrendResult(
    string FieldName,
    double AreaHectares,
    DateOnly From,
    DateOnly To,
    string Source,
    IReadOnlyList<TrendPoint> Points,
    int ScenesFound,
    int ScenesSkippedForCloud,
    IReadOnlyList<HealthAlert> Alerts,
    IReadOnlyList<string> Warnings,
    /// <summary>Technical notes for developers (not shown in the web page).</summary>
    IReadOnlyList<string>? Notes = null);
