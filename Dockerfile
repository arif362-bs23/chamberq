# ChamberQ: one container serving the API, the PWA and (with Worker__InProcess=true) the background jobs.
# Build:  docker build -t chamberq .
# Run:    see docs/deploy-test.md for the required settings.

# ---- 1. The Angular PWA, built into the API's wwwroot ----
FROM node:24-bookworm-slim AS web
WORKDIR /src/src/ChamberQ.Web
COPY src/ChamberQ.Web/package.json src/ChamberQ.Web/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY src/ChamberQ.Web/ ./
RUN npx ng build

# ---- 2. The .NET API ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src
# Restore first, from project files only, so this layer is cached until a dependency changes.
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/ChamberQ.Domain/ChamberQ.Domain.csproj src/ChamberQ.Domain/
COPY src/ChamberQ.Application/ChamberQ.Application.csproj src/ChamberQ.Application/
COPY src/ChamberQ.Infrastructure/ChamberQ.Infrastructure.csproj src/ChamberQ.Infrastructure/
COPY src/ChamberQ.Api/ChamberQ.Api.csproj src/ChamberQ.Api/
RUN dotnet restore src/ChamberQ.Api/ChamberQ.Api.csproj
COPY src/ChamberQ.Domain/ src/ChamberQ.Domain/
COPY src/ChamberQ.Application/ src/ChamberQ.Application/
COPY src/ChamberQ.Infrastructure/ src/ChamberQ.Infrastructure/
COPY src/ChamberQ.Api/ src/ChamberQ.Api/
COPY --from=web /src/src/ChamberQ.Api/wwwroot/ src/ChamberQ.Api/wwwroot/
RUN dotnet publish src/ChamberQ.Api/ChamberQ.Api.csproj -c Release --no-restore -o /app

# ---- 3. Runtime: small, non-root, with time-zone data (chambers use Asia/Dhaka) ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=api /app ./
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_RUNNING_IN_CONTAINER=true
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "ChamberQ.Api.dll"]
