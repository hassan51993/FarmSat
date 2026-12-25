using FarmSat.Core.Geo;
using FarmSat.Core.Stac;

namespace FarmSat.Core.Analysis;

public sealed record AnalysisOptions
{
    /// <summary>How many days back to look for an image.</summary>
    public int Days { get; init; } = 45;
    /// <summary>Last day of the search window (default: today, UTC).</summary>
    public DateOnly? To { get; init; }
    /// <summary>Largest share of the field that may be under cloud (0..1).</summary>
    public double MaxFieldCloud { get; init; } = 0.2;
    /// <summary>Scenes over 95% cloud are skipped without reading them.</summary>
    public double MaxSceneCloud { get; init; } = 95;
    public int MaxScenesToCheck { get; init; } = 8;
    /// <summary>Output pixel size; Sentinel-2 red and NIR are 10 m.</summary>
    public double PixelMeters { get; init; } = 10;
    public int MaxImageSide { get; init; } = 2000;
    /// <summary>When set, use the clear image closest to this date (within <see cref="WindowDays"/>) instead of the newest.</summary>
    public DateOnly? Target { get; init; }
    public int WindowDays { get; init; } = 10;
}

public sealed record IndexStats(double Mean, double Median, double Min, double Max, double P10, double P90);

public sealed record ClassShare(string Key, string LabelAr, string LabelEn, double Share, string Color);

public sealed record HealthSummary(string Status, string HeadlineAr, string HeadlineEn, IReadOnlyList<string> DetailsAr, IReadOnlyList<string> DetailsEn);

public sealed record SceneInfo(string Id, DateTimeOffset Datetime, string? Platform, double SceneCloudCover, string Source);

public sealed record AnalysisResult(
    string FieldName,
    double AreaHectares,
    SceneInfo Scene,
    double FieldCloudFraction,
    double ValidFraction,
    IndexStats Ndvi,
    IndexStats Savi,
    IReadOnlyList<ClassShare> Classes,
    HealthSummary Summary,
    GeoBounds ImageBounds,
    int ImageWidth,
    int ImageHeight,
    byte[] TrueColorPng,
    byte[] NdviPng,
    byte[] SaviPng,
    float[] NdviGrid,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<StacItem> ScenesConsidered,
    /// <summary>Technical notes for developers (not shown in the web page).</summary>
    IReadOnlyList<string>? Notes = null,
    /// <summary>Moisture index; missing when the scene has no SWIR band.</summary>
    IndexStats? Ndmi = null,
    byte[]? NdmiPng = null,
    /// <summary>Open-water index; missing when the scene has no green band.</summary>
    IndexStats? Ndwi = null,
    byte[]? NdwiPng = null,
    /// <summary>Share of the clear field with NDWI above <see cref="Indices.WaterThreshold"/>.</summary>
    double? WaterShare = null);

public sealed class NoImageFoundException(string message) : Exception(message);
