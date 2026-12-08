FROM mcr.microsoft.com/dotnet/sdk:11.0@sha256:6a14ece77c00a311b43289dd63ba7ae5aec70242374648fb9c32e629a1434f7d AS builder

ARG HOMEASSISTANT__HOST
ARG HOMEASSISTANT__PORT
ARG HOMEASSISTANT__SSL

ENV PATH="/root/.dotnet/tools:${PATH}"

COPY . /app

WORKDIR /app

RUN --mount=type=secret,id=ha_token \
export HOMEASSISTANT__TOKEN="$(cat /run/secrets/ha_token)" && \
dotnet restore ./NuttyTree.NetDaemon.sln && \
dotnet build --no-restore -c Release /p:SelfContained=false ./NuttyTree.NetDaemon.sln


FROM builder AS tester

RUN dotnet test --solution ./NuttyTree.NetDaemon.sln --no-build -c Release /p:SelfContained=false


FROM tester AS publisher

RUN dotnet publish --no-build --self-contained false -c Release -o out ./src/NuttyTree.NetDaemon/NuttyTree.NetDaemon.csproj


FROM mcr.microsoft.com/dotnet/aspnet:11.0@sha256:ec42ae2b180bd5ac1bb71d9aa746edacde13428a75ebc4d859917742a63edc30

RUN apt-get update -y \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app

COPY --from=publisher /app/out .
ENTRYPOINT ["dotnet", "NuttyTree.NetDaemon.dll"]
