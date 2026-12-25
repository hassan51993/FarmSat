> **Work in progress, not final, not for production use.**

# FarmSat

**Crop health for any farm field, from free satellite images: draw the field on a map and see NDVI in seconds. No account, no API key.**

[![CI](https://github.com/hassan51993/FarmSat/actions/workflows/ci.yml/badge.svg)](https://github.com/hassan51993/FarmSat/actions/workflows/ci.yml)
[![Docker](https://github.com/hassan51993/FarmSat/actions/workflows/docker.yml/badge.svg)](https://github.com/hassan51993/FarmSat/actions/workflows/docker.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-green.svg)](LICENSE)
![Version](https://img.shields.io/badge/version-0.1.0--alpha-orange.svg)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4.svg)
![Data: Copernicus Sentinel-2](https://img.shields.io/badge/data-Sentinel--2%20(free)-1a9850.svg)

![FarmSat: centre pivots on the Cairo–Alexandria desert road, true colour, then NDVI, then the trend over six months](docs/img/demo.gif)

<sub>Real Sentinel-2 data over public centre pivots on the Cairo–Alexandria desert road, Egypt.</sub>

## Why

Satellite crop monitoring usually means a paid platform, a sign-up form, an API key, or a GIS stack with GDAL.
The data itself is free: the European Copernicus programme publishes a fresh 10 m image of almost every field on
Earth every few days. FarmSat is the short path from "here is my field" to "this corner looks weak", for farmers,
agronomists and developers.

- **Free data, no keys.** Sentinel-2 L2A from the public AWS Open Data copy and the Earth Search STAC API.
- **Map first.** Draw the field or type a point and radius; the health layer lands on the map.
- **Small and portable.** One .NET service plus a React page. A pure C# Cloud Optimized GeoTIFF reader fetches
  only the pixels over your field, so there is no GDAL, Python or database to install.

## Features

- **Simple view for land owners (the default).** No index names: a traffic light (looks fine, keep an eye on it,
  needs action, can't tell yet), one or two things to do this week in plain words ("go and look at the south side"),
  and an honest note that it is a hint from satellite images, not an agronomist's advice. Tap any spot on the field
  to hear what it is, use the phone's location when standing in the field, save fields on the device, and see what
  changed since the last visit. Big buttons, Arabic first. The expert view keeps every index, one click away.
- **Tell it what grows there.** Pick the crop (wheat, maize, berseem, potato, tomato, citrus, olive, date palm) and,
  for field crops, the planting date; it is saved with the field. The verdict then compares the field with what is
  normal for that crop at its age (young wheat with little green is fine; a citrus grove with little green is not),
  names the growth stage, warns ahead of the stages most hurt by thirst (wheat heading, maize silking, potato tuber
  set, citrus flowering), and the water line uses the crop's own FAO-56 coefficient (ETc = Kc × ET0) for its stage.
  The trend and the PDF draw the crop's normal range next to the field's own line. Kc values and stage lengths are
  from FAO-56 Tables 11 and 12; the normal NDVI ranges are a rough guide written for FarmSat, not FAO numbers.
- **Find your town or village by name** (Arabic or English) and the map moves there, ready to draw the field.
  Free place names from GeoNames via Open-Meteo, no key.
- **On the phone like an app.** Add FarmSat to the home screen; the page opens without internet and shows your
  saved fields (a new analysis still needs the internet).
- **One zip with every file** from the page: `ndvi.tif` and `zones.tif` for QGIS or variable-rate tools, the
  pictures, the report, `summary.csv` for a spreadsheet and the field outline as GeoJSON.
- **Weak, middle and strong zones.** The field split into three zones by its own NDVI (three natural groups,
  smoothed into patches), with each zone's share and area in hectares and feddans, a plain line on where the weak
  zone is, and `zones.tif` (0 no data, 1 weak, 2 middle, 3 strong) for variable-rate tools.
- **Weather at the field this week**, from Open-Meteo (free, no key): rain, strong heat, cold nights and strong
  wind ahead, in plain words, and how much water the weather will draw (FAO-56 reference evapotranspiration, ET0),
  as millimetres a day and cubic metres per feddan or hectare a day. `farmsat weather` does the same from the command line.
- **NDVI, SAVI and NDMI layers** on a Leaflet map, with a legend, an opacity slider and a true-colour layer.
  SAVI reads better on bright desert soil and sparse planting; NDMI (moisture) shows which parts of a field are
  dry, from the short-wave infrared band.
- **Open water (NDWI).** Green and near-infrared show standing water, a pond or a flooded corner, with the share
  of the field under water. On Lake Qarun (a public lake) it marks 86% of a 700 ha circle as water; on a dry pivot, 0%.
- **Radar for cloudy weeks (experimental).** Sentinel-1 VV and VH backscatter over the field, one orbit, from
  Microsoft Planetary Computer with no account and no key. VH rises as a canopy grows, and radar sees through cloud.
- **Cloud aware.** Uses the Sentinel-2 scene classification to skip images that are cloudy *over your field*,
  not just cloudy on average.
- **Crop health, moisture and water over time.** Every clear image of the last 6 months as a chart: median NDVI
  or NDMI with the spread across the field, the share that is weak or bare, and the share under open water.
- **Compare two dates side by side.** Pick a before and an after date; FarmSat takes the clearest image near
  each one and maps where the crop got greener (blue) or less green (red), with the share of the field for each.
- **Several fields at once.** Load one GeoJSON or KML file with all your fields and get them ranked: the one that
  needs a look first is on top. Every field shows on the map, with a table, CSV, and one PDF for all of them.
- **Simple alerts.** NDVI or moisture fell since the last clear image, open water grew or shrank, the weak area grew, health slid below its
  recent peak, or there has been no clear image for weeks. `farmsat trend --fail-on-alert` exits non-zero for cron jobs.
- **Plain-language summary** in English and Arabic: how much of the field is planted, how much is weak, and where
  the weakest part is ("north-east").
- **English and Arabic interface** (right to left), picked from the browser language, one click to switch.
- **PDF report in Arabic or English:** the map, the numbers, the health classes, the trend and the alerts,
  one click from the page or `farmsat report`. Arabic is shaped and laid out right to left.
- **Files for other tools:** `ndvi.tif` and `zones.tif` (GeoTIFF for QGIS), PNG layers, `report.json`, `report.md`,
  `report.html`, `ndwi.png`, `trend.csv`, `change.png`, `compare.json`, `fields.csv` and `fields-report.pdf`.
- **Works offline** with built-in demo data, for trying it out and for tests.

| NDVI | Moisture (NDMI) | Over time | Arabic |
| --- | --- | --- | --- |
| ![NDVI layer](docs/img/map-ndvi.png) | ![NDMI moisture layer](docs/img/map-ndmi.png) | ![Trend chart](docs/img/map-trend.png) | ![Arabic interface](docs/img/map-arabic.png) |

![Seven public pivots ranked on the map](docs/img/map-fields.png)

<img src="docs/img/compare.png" alt="Two dates side by side: bare in September, planted in December, and the change map" width="340">

*Two dates on a public pivot: bare in September, planted by December. Blue is greener, red is less green; gray in a
picture is cloud and is left out of the change.*

## Quick start

**Docker** (the only requirement):

```bash
git clone https://github.com/hassan51993/FarmSat && cd FarmSat
docker compose up            # open http://localhost:8080
```

Click **Try a sample field**, then **Analyze the field**. No internet for satellite data? Run
`FARMSAT_SOURCE=demo docker compose up` or tick **Demo data**.

**From source** (.NET 10 SDK and Node.js 22):

```bash
cd web && npm ci && npm run build && cd ..   # builds the page into the API
dotnet run --project src/FarmSat.Api         # http://localhost:5080
```

Open `http://localhost:5080/#15/30.4016/30.3978` to start zoomed in on the pivots in the GIF.

### Command line

```bash
dotnet run --project src/FarmSat.Cli -- check --lat 30.4071 --lon 30.3908 --radius 280
dotnet run --project src/FarmSat.Cli -- check --geojson samples/sample-pivot.geojson --out out
dotnet run --project src/FarmSat.Cli -- check --kml my-field.kml --days 60 --max-cloud 0.3
dotnet run --project src/FarmSat.Cli -- trend --geojson samples/sample-pivot.geojson --days 180 --fail-on-alert
dotnet run --project src/FarmSat.Cli -- report --geojson samples/sample-pivot.geojson --lang ar   # report.pdf
dotnet run --project src/FarmSat.Cli -- compare --geojson samples/sample-pivot.geojson --before 2026-09-15 --after 2026-12-21
dotnet run --project src/FarmSat.Cli -- fields --geojson samples/desert-road-pivots.geojson --lang en   # 7 public pivots, ranked
dotnet run --project src/FarmSat.Cli -- radar --geojson samples/sample-pivot.geojson --days 90   # experimental Sentinel-1
dotnet run --project src/FarmSat.Cli -- report --lat 30.4071 --lon 30.3908 --radius 280 --crop wheat --planted 2026-11-15
dotnet run --project src/FarmSat.Cli -- weather --lat 30.4071 --lon 30.3908 --crop citrus --lang ar
```

`--source auto` (default: Earth Search, then the public AWS bucket), `earth-search`, `aws-bucket` or `demo`.

### HTTP API

```bash
curl -X POST localhost:5080/api/analyze -H 'content-type: application/json' \
  -d '{"lat":30.4071,"lon":30.3908,"radiusMeters":280}'      # or {"geometry": <GeoJSON Polygon>}
curl -X POST localhost:5080/api/trend -H 'content-type: application/json' \
  -d '{"lat":30.4071,"lon":30.3908,"radiusMeters":280,"days":180}'
curl -X POST localhost:5080/api/report -H 'content-type: application/json' -o report.pdf \
  -d '{"lat":30.4071,"lon":30.3908,"radiusMeters":280,"lang":"en"}'
curl -X POST localhost:5080/api/compare -H 'content-type: application/json' \
  -d '{"lat":30.4071,"lon":30.3908,"radiusMeters":280,"before":"2026-09-15","after":"2026-12-21"}'
curl -X POST localhost:5080/api/analyze -H 'content-type: application/json' \
  -d '{"lat":30.4071,"lon":30.3908,"radiusMeters":280,"crop":"wheat","planted":"2026-11-15"}'   # GET /api/crops lists the crops
curl -X POST localhost:5080/api/fields -H 'content-type: application/json' \
  -d "{\"geoJson\": $(cat samples/desert-road-pivots.geojson)}"        # /api/fields/report for the PDF
```

### Your own field

Draw it on the map, or export the boundary from Google Earth as KML. **Keep your own coordinates out of git:**
name the file `farms.local.geojson` or `*.local.kml`; `.gitignore` already skips those.

## How it works

1. Finds Sentinel-2 L2A scenes over the field (STAC search, or by MGRS tile in the public bucket).
2. Reads the scene classification layer (20 m) for the field only, and skips cloudy scenes.
3. Reads red and near-infrared (10 m) with HTTP range requests, resampled onto a Web Mercator grid that Leaflet
   draws as an image overlay.
4. Computes NDVI = (NIR − Red) / (NIR + Red), SAVI with L = 0.5, NDMI = (NIR − SWIR1) / (NIR + SWIR1)
   from the 20 m short-wave infrared band, and NDWI = (Green − NIR) / (Green + NIR), where above 0.2 counts as
   open water. Then the health classes and a summary.

## Data and licences

| Source | Resolution | Account | Notes |
| --- | --- | --- | --- |
| Sentinel-2 L2A via [Earth Search](https://github.com/Element84/earth-search) | 10 m | No | Free, no service guarantee |
| The same data in the public [`sentinel-cogs`](https://registry.opendata.aws/sentinel-2-l2a-cogs/) AWS bucket | 10 m | No | Used when the API is down |
| Sentinel-1 GRD via [Microsoft Planetary Computer](https://planetarycomputer.microsoft.com/dataset/sentinel-1-grd) | 10 m | No (a short-lived read token, given to anyone) | Experimental radar layer |
| Weather from [Open-Meteo](https://open-meteo.com/) | about 10 km | No | Free for non-commercial use, [CC BY 4.0](https://open-meteo.com/en/license) |
| [OpenStreetMap](https://www.openstreetmap.org/copyright) tiles | | No | Base map |

The PDF uses the IBM Plex Sans Arabic font under the [SIL Open Font License](src/FarmSat.Pdf/Fonts/OFL.txt).

Images are under the [Copernicus Sentinel data licence](https://sentinels.copernicus.eu/documents/247904/690755/Sentinel_Data_Legal_Notice):
use, change and share with attribution. Every output carries **"Contains modified Copernicus Sentinel data [year]"**.

## Limits (please read)

- 10 m pixels: single young trees and planting pits are too small to see.
- The simple view's light and advice are hints from images, not an agronomist's advice. The water figure from ET0 is
  for a crop covering the whole field; young or sparse crops need less, and the crop type changes it.
- The normal NDVI range for each crop is approximate: variety, plant density, soil and, in orchards, how much ground
  the trees cover all move it. The satellite cannot tell the crop by itself; the comparison is only as good as the
  crop and planting date you give.
- NDVI and SAVI are indicators, not a diagnosis. Dust, haze and thin cloud lower them. A drop can be harvest.
- The health classes (bare < 0.15, weak < 0.30, moderate < 0.50, healthy ≥ 0.50 NDVI) are tuned roughly for
  irrigated desert land and will change.
- Some files say "apply offset −0.1" while the pixels are already harmonized; FarmSat detects this and does not
  apply it twice ([docs/data-notes.md](docs/data-notes.md)).

## Roadmap

Done in 0.1: map, NDVI, SAVI and NDMI, cloud-aware image choice, trend over time (health, moisture and open water), alerts, PDF report,
two-date comparison, several fields at once, open water (NDWI), English and Arabic.

Next (ideas, open for discussion in the issues):

1. Radar: thermal-noise removal and terrain flattening, and radar in the alerts once it is less experimental.

**Good first issues** (small, well defined, no satellite knowledge needed):

- Open one GeoJSON or KML field file in the single-field tabs (the "Several fields" tab already reads files).
- "Download CSV" button under the trend chart (the CLI already writes `trend.csv`).
- Dark mode for the page and the chart.
- Remember the last field in the browser (localStorage), so a reload keeps it.
- A French or Spanish translation in `web/src/i18n.ts`.
- BigTIFF support in the COG reader (`src/FarmSat.Core/Raster/CogReader.cs`).

See [CONTRIBUTING.md](CONTRIBUTING.md).

## Project layout

```
src/FarmSat.Core    geometry, UTM/MGRS, COG reader, STAC sources, NDVI/SAVI, trend, alerts, reports
src/FarmSat.Pdf     PDF report (SkiaSharp + HarfBuzz, IBM Plex Sans Arabic, OFL)
src/FarmSat.Cli     farmsat check | trend | report
src/FarmSat.Api     ASP.NET Core minimal API, serves the web page
web/                React + Vite + Leaflet + Leaflet-Geoman
tests/              xUnit (core and API); web: Vitest and Playwright
samples/            a public sample field
```

## Tests

```bash
dotnet test FarmSat.slnx --filter "Category!=Live"           # offline
FARMSAT_LIVE=1 dotnet test --filter Category=Live            # reads real Sentinel-2 data
cd web && npm test                                           # page logic in jsdom
cd web && npx playwright install chromium && npm run e2e     # real browser, demo data
```

## Licence

[MIT](LICENSE). Versions stay 0.x until the tool is stable. [العربي](README.ar.md)
