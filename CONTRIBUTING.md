# Contributing to FarmSat

Thanks for helping. FarmSat is a work in progress (0.x), so small, focused pull requests are the easiest to
review and merge.

## Good places to start

Look for issues labelled **good first issue**, or pick one from the list in the README roadmap. Comment on the
issue before you start, so two people don't build the same thing.

## Set up

```bash
git clone https://github.com/hassan51993/FarmSat && cd FarmSat
cd web && npm ci && cd ..
dotnet test FarmSat.slnx --filter "Category!=Live"   # .NET tests, offline
cd web && npm test                                   # web tests
```

Run the app with `docker compose up`, or `cd web && npm run build && cd .. && dotnet run --project src/FarmSat.Api`.
For the web page with hot reload: `dotnet run --project src/FarmSat.Api` in one terminal and `cd web && npm run dev`
in another (Vite proxies `/api` to the API).

Tick **Demo data** in the page, or set `FARMSAT_SOURCE=demo`, to work without downloading satellite images.

## Before you open a pull request

- `dotnet test FarmSat.slnx --filter "Category!=Live"` and `cd web && npm test` pass.
- New behaviour has a test. Tests must run offline: use the demo source or `SceneBuilder` in the test helpers.
- Text a user reads is in both `en` and `ar` in `web/src/i18n.ts`.
- One change per pull request, with a short "before / after" in the description.

## Rules that keep the project open

- **No keys, tokens or real private farm coordinates in the repo.** Use `samples/`, or name your own files
  `*.local.geojson` / `*.local.kml` (git ignores them).
- **Free, account-free data by default.** A source that needs a sign-up goes behind an option and stays off by default.
- **Keep the attribution.** Every output built from Sentinel-2 carries "Contains modified Copernicus Sentinel data".
- **Keep CI cheap.** Free standard runners only; no larger runners, no big matrices.

## Questions

Open an issue with the **question** label. Please be kind; see the [Code of Conduct](CODE_OF_CONDUCT.md).
