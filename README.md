> **Work in progress, not final, not for production use.**
> المشروع لسه تحت التطوير ومش نهائي، ومينفعش يتستخدم في شغل حقيقي.

# FarmSat

See your farm field from space. Draw the field on a map (or type its coordinates), and FarmSat finds the
newest cloud-free **Sentinel-2** image, colours the field by crop health (**NDVI** and **SAVI**), and writes a
short summary in Arabic and English.

Free data only: no account, no API key, no paid imagery. [العربي](README.ar.md)

## What it does today (0.1.0-alpha)

- **Map first:** a web page with a Leaflet map. Draw the field or enter `lat, lon` and a radius, press
  *Analyze*, and the health layer appears on the map (green to red), with a legend and an opacity slider.
  Open the page as `/#16/30.4071/30.3908` (zoom/lat/lon) to start zoomed in on a spot before drawing.
- **Finds the image:** searches the last 45 days (configurable), skips scenes that are cloudy *over your field*
  (using the Sentinel-2 scene classification layer), and picks the newest clear one.
- **Two indices:** NDVI, and SAVI, which reads better on bright desert soil and sparse planting.
- **Plain summary:** health status, share of the field that is planted, share that is weak, and where the weakest
  part is (north-east, centre, ...).
- **CLI + reports:** `truecolor.png`, `ndvi.png`, `savi.png`, `ndvi.tif` (GeoTIFF for QGIS), `report.json`,
  `report.md`, `report.html`.
- **No GDAL needed:** a small pure C# reader for Cloud Optimized GeoTIFFs fetches only the part of the image
  over your field.

## Quick start

Requirements: [.NET 10 SDK](https://dotnet.microsoft.com/download) and Node.js 22.

```bash
# 1. web UI (built into the API's wwwroot)
cd web && npm ci && npm run build && cd ..

# 2. run the API + map on http://localhost:5080
dotnet run --project src/FarmSat.Api
```

Open http://localhost:5080, click **جرّب على حقل عيّنة** (sample field), then **حلّل الأرض** (analyze).
Tick **بيانات تجريبية** to use the built-in demo scene with no internet.

Or with Docker (not tested yet):

```bash
docker build -t farmsat . && docker run -p 8080:8080 farmsat
```

### CLI

```bash
dotnet run --project src/FarmSat.Cli -- check --geojson samples/sample-pivot.geojson --out out
dotnet run --project src/FarmSat.Cli -- check --lat 30.4071 --lon 30.3908 --radius 280
dotnet run --project src/FarmSat.Cli -- check --kml my-field.kml --days 60 --max-cloud 0.3
```

Sources: `--source auto` (default: Earth Search STAC API, then the public AWS bucket), `earth-search`,
`aws-bucket`, or `demo`.

### Your own field

Export the field boundary from Google Earth as KML, or draw it on the map. **Keep your own coordinates out of
the repo:** name the file `farms.local.geojson` or `*.local.kml`; `.gitignore` already skips those.

## Data and licences

| Source | Resolution | Account | Notes |
| --- | --- | --- | --- |
| Sentinel-2 L2A via [Earth Search](https://github.com/Element84/earth-search) | 10 m | No | Free, no service guarantee |
| Same data via the public `sentinel-cogs` AWS bucket | 10 m | No | Fallback when the API is down |

Images are under the [Copernicus Sentinel data licence](https://sentinels.copernicus.eu/documents/247904/690755/Sentinel_Data_Legal_Notice):
use, change and share with attribution. Every output carries **"Contains modified Copernicus Sentinel data [year]"**.

## Limits (please read)

- 10 m pixels: you will not see single young palms or planting pits.
- NDVI and SAVI are indicators, not a diagnosis. Dust, haze and thin cloud can lower values.
- Health classes (bare < 0.15, weak < 0.30, moderate < 0.50, healthy ≥ 0.50 NDVI) are tuned roughly for
  reclaimed desert land and will change.
- Some files say "apply offset -0.1" while the pixels are already harmonized; FarmSat detects this and does not
  apply it twice (see [docs/data-notes.md](docs/data-notes.md)).

## Project layout

```
src/FarmSat.Core    geometry, UTM/MGRS, COG reader, STAC sources, NDVI/SAVI, reports
src/FarmSat.Cli     farmsat check ...
src/FarmSat.Api     ASP.NET Core minimal API + serves the web UI
web/                React + Vite + Leaflet + Leaflet-Geoman
tests/              xUnit (core + API), web: Vitest, Playwright e2e
samples/            a public sample field
tools/              optional Python cross-check
```

## Tests

```bash
dotnet test --filter "Category!=Live"                       # 35 tests, offline
FARMSAT_LIVE=1 dotnet test --filter Category=Live            # reads real Sentinel-2 data
cd web && npm test                                           # UI flow in jsdom
cd web && npx playwright install chromium && npm run e2e     # real browser, demo scene
```

## Roadmap

1. Health trend over time per field.
2. Alert when part of a field drops.
3. Arabic PDF report with the map and numbers.
4. More indices: NDMI (moisture), NDWI (water).

## Licence

[MIT](LICENSE). Versions stay 0.x until the tool is stable.
