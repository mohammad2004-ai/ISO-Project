FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ZU.IsoSystem.Api/ZU.IsoSystem.Api.csproj ZU.IsoSystem.Api/
RUN dotnet restore ZU.IsoSystem.Api/ZU.IsoSystem.Api.csproj

COPY ZU.IsoSystem.Api/ ZU.IsoSystem.Api/
RUN dotnet publish ZU.IsoSystem.Api/ZU.IsoSystem.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

ENV ASPNETCORE_URLS=http://0.0.0.0:5299
ENV ZU_JSON_STORAGE_ROOT=/data/json-storage

RUN mkdir -p /data/json-storage && chown -R app:app /data /app
USER app

COPY --from=build /app/publish .
EXPOSE 5299

HEALTHCHECK --interval=30s --timeout=5s --start-period=15s --retries=3 \
  CMD curl -fsS http://127.0.0.1:5299/api/v1/health/live || exit 1

ENTRYPOINT ["dotnet", "ZU.IsoSystem.Api.dll"]
