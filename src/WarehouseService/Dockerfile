# Build context is the repository root (see docker-compose.yml), because the service
# also needs the shared Contracts and BuildingBlocks projects.
#
# The stage layout (base → build → publish → final) is the standard one that Rider and
# Visual Studio understand: when you debug in Docker from the IDE ("fast mode"), only the
# "base" stage is built, and the IDE mounts its own build output into the container.

# ---- base: small runtime image (also used by the IDE when debugging in Docker) ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS base
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
HEALTHCHECK --interval=10s --timeout=3s --start-period=30s --retries=3 \
  CMD wget -qO- http://localhost:8080/health > /dev/null || exit 1

# ---- build: full SDK ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

# Restore first, in its own layer: it is only re-run when a .csproj changes, not on every code change.
COPY src/Contracts/Contracts.csproj src/Contracts/
COPY src/BuildingBlocks/BuildingBlocks.csproj src/BuildingBlocks/
COPY src/WarehouseService/WarehouseService.csproj src/WarehouseService/
RUN dotnet restore src/WarehouseService/WarehouseService.csproj

COPY src/Contracts/ src/Contracts/
COPY src/BuildingBlocks/ src/BuildingBlocks/
COPY src/WarehouseService/ src/WarehouseService/

# ---- publish ----
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish src/WarehouseService/WarehouseService.csproj -c $BUILD_CONFIGURATION -o /app/publish --no-restore /p:UseAppHost=false

# ---- final: what docker compose runs ----
FROM base AS final
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "WarehouseService.dll"]
