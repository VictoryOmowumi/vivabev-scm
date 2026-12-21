# The whole app in one image: the React front end is built, then served by the API from wwwroot.
# Build from the repo root:  docker build -t vivabev-scm .

# ---- 1. Front end -------------------------------------------------------------------------------------------
FROM node:26-alpine AS web
WORKDIR /web
COPY src/web/package.json src/web/package-lock.json ./
RUN npm ci
COPY src/web/ ./
RUN npm run build

# ---- 2. API -------------------------------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src
COPY global.json Directory.Build.props ./
COPY src/api/ src/api/
RUN dotnet publish src/api/VivaBev.Api.Host/VivaBev.Api.Host.csproj -c Release -o /app

# ---- 3. Runtime ---------------------------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=api /app ./
COPY --from=web /web/dist ./wwwroot

# Sign-in keys live on a volume mounted here, owned by the non-root user the app runs as
RUN mkdir /keys && chown "$APP_UID" /keys

ENV ASPNETCORE_HTTP_PORTS=8080 \
    Hosting__DataProtectionKeysPath=/keys
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "VivaBev.Api.Host.dll"]
