# ── Build stage ────────────────────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY InfoJoy.Api.csproj .
RUN dotnet restore --no-cache
COPY . .
RUN dotnet publish -c Release -o /app/publish \
    --no-restore \
    /p:TreatWarningsAsErrors=false \
    /p:WarningsAsErrors=""

# ── Runtime stage ──────────────────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app

# Install curl for health checks, clean up apt cache
RUN apt-get update && apt-get install -y --no-install-recommends curl && rm -rf /var/lib/apt/lists/*

# Non-root user for production security
RUN groupadd -r appuser && useradd -r -g appuser appuser

# Copy published output
COPY --from=build /app/publish .

# Create exports directory with correct ownership
RUN mkdir -p /app/exports && chown -R appuser:appuser /app

# Health check at container level
HEALTHCHECK --interval=15s --timeout=5s --start-period=60s --retries=5 \
    CMD curl -sf http://localhost:5000/health || exit 1

USER appuser
EXPOSE 5000
ENV ASPNETCORE_URLS=http://+:5000
ENV DOTNET_RUNNING_IN_CONTAINER=true
ENV DOTNET_GCConserve=1
ENTRYPOINT ["dotnet", "InfoJoy.Api.dll"]
