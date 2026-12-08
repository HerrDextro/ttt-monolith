# syntax=docker/dockerfile:1

# 1) Web app: SvelteKit static build.
FROM node:22-alpine AS web
WORKDIR /src/web
COPY web/package.json web/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY web/ ./
RUN npm run build

# 2) API: Native AOT publish (the -aot SDK image includes clang).
FROM mcr.microsoft.com/dotnet/sdk:10.0-noble-aot AS api
WORKDIR /src
COPY src/Cube4.Engine/Cube4.Engine.csproj src/Cube4.Engine/
COPY src/Cube4.Api/Cube4.Api.csproj src/Cube4.Api/
RUN dotnet restore src/Cube4.Api/Cube4.Api.csproj -r linux-x64
COPY src/ src/
# Default x64 instruction set on purpose: the HP T630 (AMD GX-420GI) has no AVX2.
RUN dotnet publish src/Cube4.Api/Cube4.Api.csproj -c Release -r linux-x64 --no-restore -o /out \
 && rm -f /out/*.dbg /out/*.pdb /out/*.staticwebassets.endpoints.json \
 && mkdir -p /data && chown 1654:1654 /data
COPY --from=web /src/web/build /out/wwwroot

# 3) Runtime: Ubuntu chiseled, no shell, non-root user "app" (uid 1654).
FROM mcr.microsoft.com/dotnet/runtime-deps:10.0-noble-chiseled
WORKDIR /app
COPY --from=api /out ./
COPY --from=api --chown=1654:1654 /data /data
ENV ASPNETCORE_HTTP_PORTS=8080 \
    ConnectionStrings__Sqlite="Data Source=/data/cube4.db"
USER app
EXPOSE 8080
VOLUME ["/data"]
HEALTHCHECK --interval=30s --timeout=5s --start-period=10s CMD ["/app/Cube4.Api", "--healthcheck"]
ENTRYPOINT ["/app/Cube4.Api"]
