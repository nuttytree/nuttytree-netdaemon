FROM mcr.microsoft.com/dotnet/sdk:11.0.101@sha256:7de6e0973ac8baa9af23acc32c63d6de85604c5ca4371b5af729264520033bd8 AS builder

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


FROM mcr.microsoft.com/dotnet/aspnet:11.0.1@sha256:738441050f40a233b98e3e19a14faac545a34d7346794d6b8e6aa24b64ccdd9e

RUN apt-get update -y \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app

COPY --from=publisher /app/out .
ENTRYPOINT ["dotnet", "NuttyTree.NetDaemon.dll"]
