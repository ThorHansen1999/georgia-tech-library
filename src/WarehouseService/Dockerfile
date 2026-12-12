# Build context is the repository root (see docker-compose.yml), because the service
# also needs the shared Contracts and BuildingBlocks projects.

# ---- Build stage: full SDK ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first, in its own layer: it is only re-run when a .csproj changes, not on every code change.
COPY src/Contracts/Contracts.csproj src/Contracts/
COPY src/BuildingBlocks/BuildingBlocks.csproj src/BuildingBlocks/
COPY src/WarehouseService/WarehouseService.csproj src/WarehouseService/
RUN dotnet restore src/WarehouseService/WarehouseService.csproj

COPY src/Contracts/ src/Contracts/
COPY src/BuildingBlocks/ src/BuildingBlocks/
COPY src/WarehouseService/ src/WarehouseService/
RUN dotnet publish src/WarehouseService/WarehouseService.csproj -c Release -o /app --no-restore

# ---- Runtime stage: small image with only the ASP.NET runtime ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
HEALTHCHECK --interval=10s --timeout=3s --start-period=30s --retries=3 \
  CMD wget -qO- http://localhost:8080/health > /dev/null || exit 1
ENTRYPOINT ["dotnet", "WarehouseService.dll"]
