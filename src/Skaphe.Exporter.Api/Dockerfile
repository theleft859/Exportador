FROM node:24-alpine AS web-build
WORKDIR /web
COPY src/Skaphe.Exporter.Web/package*.json ./
RUN npm ci
COPY src/Skaphe.Exporter.Web/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet restore
RUN dotnet publish src/Skaphe.Exporter.Api/Skaphe.Exporter.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
RUN apt-get update \
    && apt-get install -y --no-install-recommends libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*
COPY --from=build /app/publish .
COPY --from=web-build /web/dist/skaphe-exporter-web/browser ./wwwroot
ENV ASPNETCORE_URLS=http://+:5080
EXPOSE 5080
ENTRYPOINT ["dotnet", "Skaphe.Exporter.Api.dll"]
