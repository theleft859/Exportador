FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet restore
RUN dotnet publish src/Skaphe.Exporter.Worker/Skaphe.Exporter.Worker.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
COPY src/Skaphe.Exporter.Worker/verapdf-auto-install.xml /tmp/verapdf-auto-install.xml
RUN apt-get update \
    && apt-get install -y --no-install-recommends \
       ca-certificates curl unzip openjdk-17-jre-headless libgssapi-krb5-2 poppler-utils ghostscript tesseract-ocr tesseract-ocr-spa icc-profiles-free \
       libimage-exiftool-perl python3 python3-venv python3-pip \
    && python3 -m venv /opt/ocrmypdf \
    && /opt/ocrmypdf/bin/pip install --no-cache-dir --upgrade pip ocrmypdf \
    && curl -fsSL https://software.verapdf.org/rel/1.30/verapdf-greenfield-1.30.4-installer.zip -o /tmp/verapdf.zip \
    && unzip -q /tmp/verapdf.zip -d /tmp \
    && java -jar /tmp/verapdf-greenfield-1.30.4/verapdf-izpack-installer-1.30.4.jar /tmp/verapdf-auto-install.xml \
    && test -x /opt/verapdf/verapdf \
    && rm -f /tmp/verapdf.zip \
    && rm -rf /tmp/verapdf-greenfield-1.30.4 \
    && rm -rf /var/lib/apt/lists/*
COPY --from=build /app/publish .
COPY src/Skaphe.Exporter.Worker/tools/pdfa /app/tools/pdfa
ENV Tools__OcrMyPdf=/opt/ocrmypdf/bin/ocrmypdf \
    Tools__PdfToText=/usr/bin/pdftotext \
    Tools__Ghostscript=/usr/bin/gs \
    Tools__ExifTool=/usr/bin/exiftool \
    Tools__VeraPdf=/opt/verapdf/verapdf \
    Tools__Tesseract=/usr/bin/tesseract \
    Tools__TesseractData=/usr/share/tesseract-ocr/5/tessdata \
    Tools__IccProfile=/app/tools/pdfa/srgb.icc \
    Tools__PdfADefinitionFile=/app/tools/pdfa/PDFA_def.ps \
    Tools__FailOnMissing=true \
    TESSDATA_PREFIX=/usr/share/tesseract-ocr/5/tessdata
ENTRYPOINT ["dotnet", "Skaphe.Exporter.Worker.dll"]
