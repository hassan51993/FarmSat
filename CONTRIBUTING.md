# Contributing

FarmSat is a work in progress. Issues and small pull requests are welcome.

- Run `dotnet test --filter "Category!=Live"` and `cd web && npm test` before a PR.
- Never commit API keys, tokens, or real private farm coordinates. Use `samples/` or `*.local.*` files.
- Keep sources free and account-free. A source that needs sign-up goes behind an option, off by default.
- Outputs built from Sentinel-2 must keep the attribution "Contains modified Copernicus Sentinel data".
