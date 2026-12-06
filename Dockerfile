# Imagem de produção do Bolão no Bigode (usada pelo Railway).
#   Construir: docker build -t bolaobigode .
#   Rodar:     docker run -p 8080:8080 -e DATABASE_URL=postgresql://... -e Admin__Senha=... bolaobigode

# --- Build -----------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restaura primeiro só com o .csproj: a camada fica em cache enquanto os
# pacotes não mudarem.
COPY BolaoBigode/BolaoBigode.csproj BolaoBigode/
RUN dotnet restore BolaoBigode/BolaoBigode.csproj

COPY BolaoBigode/ BolaoBigode/
RUN dotnet publish BolaoBigode/BolaoBigode.csproj -c Release -o /app --no-restore /p:UseAppHost=false

# --- Execução --------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/aspnet:10.0

# OCR do extrato: o pacote Tesseract traz as bibliotecas nativas só para
# Windows. No Linux usa as do sistema (Leptonica 1.82 e Tesseract 5), com os
# nomes que o pacote procura (x64/libleptonica-1.82.0.so e x64/libtesseract50.so)
# e o libdl.so usado para carregá-las. tzdata: horário de Brasília.
RUN apt-get update \
    && apt-get install -y --no-install-recommends libtesseract5 liblept5 tzdata \
    && rm -rf /var/lib/apt/lists/* \
    && ln -s /usr/lib/x86_64-linux-gnu/libdl.so.2 /usr/lib/x86_64-linux-gnu/libdl.so

WORKDIR /app
COPY --from=build /app .
RUN mkdir -p x64 \
    && ln -sf /usr/lib/x86_64-linux-gnu/liblept.so.5 x64/libleptonica-1.82.0.so \
    && ln -sf /usr/lib/x86_64-linux-gnu/libtesseract.so.5 x64/libtesseract50.so

ENV TZ=America/Sao_Paulo \
    ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    Proxy__Habilitado=true

EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "BolaoBigode.dll"]
