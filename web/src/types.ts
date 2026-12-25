export type Geometry = { type: 'Polygon'; coordinates: number[][][] };

export type IndexStats = { mean: number; median: number; min: number; max: number; p10: number; p90: number };

export type Report = {
  tool: string;
  version: string;
  disclaimer: string;
  attribution: string;
  field: { name: string; areaHectares: number };
  scene: { id: string; datetime: string; platform: string | null; sceneCloudCover: number; source: string };
  fieldCloudFraction: number;
  validFraction: number;
  ndvi: IndexStats;
  savi: IndexStats;
  ndmi?: IndexStats | null;
  ndwi?: IndexStats | null;
  waterShare?: number | null;
  classes: { key: string; labelAr: string; labelEn: string; share: number; color: string }[];
  summary: { status: string; headlineAr: string; headlineEn: string; detailsAr: string[]; detailsEn: string[] };
  imageBounds: { west: number; south: number; east: number; north: number };
  image: { width: number; height: number };
  warnings: string[];
  legend: { value: number; color: string }[];
  moistureLegend?: { value: number; color: string }[];
  waterLegend?: { value: number; color: string }[];
  /** The result in plain words for a land owner who is not an expert. */
  plain?: Plain;
  crop?: CropAssessment | null;
  zones?: Zones;
};

export type Zone = { id: number; key: string; labelAr: string; labelEn: string; share: number; areaHectares: number; feddans: number; meanNdvi: number | null; color: string };

export type Zones = { uniform: boolean; lowThreshold: number | null; highThreshold: number | null; zones: Zone[]; linesAr: string[]; linesEn: string[] };

export type Light = 'green' | 'yellow' | 'red' | 'grey';

export type Plain = {
  light: Light;
  titleAr: string;
  titleEn: string;
  doAr: string[];
  doEn: string[];
  spotAr?: string | null;
  spotEn?: string | null;
  imageAgeDays: number;
  noteAr: string;
  noteEn: string;
};

/** A coarse letter map of the field: b bare, w weak, m moderate, h healthy, . outside or cloud; rows from the north-west. */
export type Cells = { width: number; height: number; cells: string };

export type AnalyzeResponse = {
  report: Report;
  field: Geometry;
  cells?: Cells;
  images: { trueColor: string; ndvi: string; savi: string; ndmi?: string | null; ndwi?: string | null; zones?: string | null };
};

type CropPart = { crop?: string; planted?: string };

export type AnalyzeRequest =
  | ({ geometry: Geometry; days?: number; maxCloud?: number; source?: string; name?: string } & CropPart)
  | ({ lat: number; lon: number; radiusMeters: number; days?: number; maxCloud?: number; source?: string; name?: string } & CropPart);

/** The field against what is normal for the user's crop at its age. */
export type CropAssessment = {
  key: string; nameAr: string; nameEn: string; perennial: boolean; planted: string | null; imageDate: string;
  ageDays: number | null; stage: string; phaseAr: string | null; phaseEn: string | null; kc: number;
  expectedLow: number; expectedHigh: number; actual: number | null;
  status: 'normal' | 'above' | 'below' | 'far-below' | 'unknown';
  linesAr: string[]; linesEn: string[]; source: string; noteAr: string; noteEn: string;
};

export type LayerKey = 'ndvi' | 'savi' | 'ndmi' | 'ndwi' | 'trueColor' | 'change' | 'radar' | 'zones';

export type RadarPoint = { date: string; sceneId: string; vvDb: number; vhDb: number; vhMinusVvDb: number; validFraction: number };

export type RadarResponse = {
  radar: {
    experimental: string; experimentalAr: string; source: string; orbitState: string; relativeOrbit: number | null;
    passesFound: number; points: RadarPoint[]; warnings: string[]; attribution: string;
    imageBounds: { west: number; south: number; east: number; north: number };
    legend: { value: number; color: string }[];
  };
  image: string | null;
};

export type FieldsRequest = { geoJson?: unknown; kml?: string; days?: number; maxCloud?: number; source?: string };

export type FieldRow = {
  rank: number;
  name: string;
  areaHectares: number;
  field: Geometry;
  error: string | null;
  report: Report | null;
  images: { ndvi: string } | null;
};

export type FieldsResponse = { headlineAr: string; headlineEn: string; totalAreaHectares: number; needAttention: number; fields: FieldRow[] };

export type CompareSide = { report: Report; images: { trueColor: string | null; ndvi: string } };

export type CompareResponse = {
  field: Geometry;
  before: CompareSide;
  after: CompareSide;
  change: { meanChange: number; improvedShare: number; declinedShare: number; threshold: number; validFraction: number };
  headlineAr: string;
  headlineEn: string;
  changeImage: string;
  changeLegend: { value: number; color: string }[];
  warnings: string[];
};

export type TrendPoint = {
  date: string;
  sceneId: string;
  ndviMedian: number;
  ndviMean: number;
  ndviP10: number;
  ndviP90: number;
  saviMedian: number;
  lowShare: number;
  validFraction: number;
  fieldCloudFraction: number;
  ndmiMedian?: number | null;
  ndmiP10?: number | null;
  ndmiP90?: number | null;
  waterShare?: number | null;
};

export type HealthAlert = { kind: string; severity: 'info' | 'warning' | 'high'; date: string; messageAr: string; messageEn: string; value: number | null };

export type Trend = {
  attribution: string;
  field: { name: string; areaHectares: number };
  from: string;
  to: string;
  source: string;
  scenesFound: number;
  scenesSkippedForCloud: number;
  points: TrendPoint[];
  /** With a crop: the rough normal NDVI range for it at each date. */
  expected?: { date: string; low: number; high: number; stage: string; phaseAr: string | null; phaseEn: string | null }[] | null;
  alerts: HealthAlert[];
  warnings: string[];
};

export type WeatherDay = { date: string; tMaxC: number; tMinC: number; rainMm: number; et0Mm: number | null; windMaxKmh: number; forecast: boolean };

export type WeatherResponse = {
  lat: number; lon: number; source: string; attribution: string;
  days: WeatherDay[];
  outlook: {
    rainPast7Mm: number; rainNext7Mm: number; et0Next7PerDayMm: number;
    waterM3PerFeddanPerDay: number; waterM3PerHectarePerDay: number;
    heatDays: string[]; coldDays: string[]; windyDays: string[];
    linesAr: string[]; linesEn: string[];
    crop?: { key: string; nameAr: string; nameEn: string; phaseAr: string | null; phaseEn: string | null; kc: number;
      etcPerDayMm: number; m3PerFeddanPerDay: number; m3PerHectarePerDay: number } | null;
  };
};
