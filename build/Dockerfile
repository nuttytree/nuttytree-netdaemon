FROM mcr.microsoft.com/dotnet/sdk:11.0@sha256:2a660309f71c98a08ed4f643fa97af262918c1ceb692121c05b08ad9b5e36e01 AS builder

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


FROM mcr.microsoft.com/dotnet/aspnet:11.0@sha256:5cc5fe85eb117efd296c76547c44d24ff2aea1e90000a881f0a1c15748efda60

RUN apt-get update -y \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app

COPY --from=publisher /app/out .
ENTRYPOINT ["dotnet", "NuttyTree.NetDaemon.dll"]
