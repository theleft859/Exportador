FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet restore
RUN dotnet publish src/Skaphe.Exporter.Worker/Skaphe.Exporter.Worker.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
RUN apt-get update \
    && apt-get install -y --no-install-recommends \
       libgssapi-krb5-2 poppler-utils ghostscript tesseract-ocr tesseract-ocr-spa \
       libimage-exiftool-perl python3 python3-venv python3-pip \
    && python3 -m venv /opt/ocrmypdf \
    && /opt/ocrmypdf/bin/pip install --no-cache-dir --upgrade pip ocrmypdf \
    && rm -rf /var/lib/apt/lists/*
COPY --from=build /app/publish .
ENV Tools__OcrMyPdf=/opt/ocrmypdf/bin/ocrmypdf \
    Tools__PdfToText=/usr/bin/pdftotext \
    Tools__Ghostscript=/usr/bin/gs \
    Tools__ExifTool=/usr/bin/exiftool \
    TESSDATA_PREFIX=/usr/share/tesseract-ocr/5/tessdata
ENTRYPOINT ["dotnet", "Skaphe.Exporter.Worker.dll"]
