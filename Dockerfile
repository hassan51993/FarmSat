# Build the web UI, then the API, then a small runtime image that serves both on port 8080.
FROM node:22-alpine AS web
WORKDIR /src/web
COPY web/package*.json ./
RUN npm ci
COPY web/ ./
RUN npx vite build --outDir /out/wwwroot

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src
COPY . .
RUN dotnet publish src/FarmSat.Api -c Release -o /out/app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=api /out/app ./
COPY --from=web /out/wwwroot ./wwwroot
ENV ASPNETCORE_URLS=http://+:8080 FARMSAT_SOURCE=auto
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "FarmSat.Api.dll"]
