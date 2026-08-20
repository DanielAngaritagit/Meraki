# Build de dos etapas: la primera compila con el SDK completo, la segunda solo lleva el runtime
# de ASP.NET (imagen final mucho más liviana). Construir desde la raíz del repo (necesita ver
# src/ completo para resolver las referencias entre proyectos).

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/ECommerce.Web/ECommerce.Web.csproj -c Release -o /app/publicado

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app

# QuestPDF (factura en PDF) usa SkiaSharp por debajo, que necesita estas librerías nativas del
# sistema — sin ellas, generar un PDF aborta el proceso a nivel nativo (SIGABRT / exit 134) en vez
# de lanzar una excepción .NET normal, porque la imagen base de ASP.NET no las trae por defecto.
RUN apt-get update && apt-get install -y --no-install-recommends \
    libfontconfig1 \
    libfreetype6 \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publicado .

ENV ASPNETCORE_ENVIRONMENT=Production
# Render (y hosts similares) inyectan PORT en tiempo de ejecución — Kestrel tiene que escuchar
# ahí, no en un puerto fijo. ${PORT:-10000} usa 10000 si PORT no viene definida (ej. al correr
# el contenedor en local para probar).
ENTRYPOINT ["sh", "-c", "ASPNETCORE_URLS=http://+:${PORT:-10000} dotnet ECommerce.Web.dll"]
