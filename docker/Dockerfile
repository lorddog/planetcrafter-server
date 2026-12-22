# syntax=docker/dockerfile:1
#
# Planet Crafter dedicated server: the Windows game runs under Wine; the server plugin is built
# from this repository inside the container, against the game version that SteamCMD installed.
#
# Build context: the repository root (see compose.yaml).
#
#   /server/game    game installation, BepInEx and the built plugin   (volume, one per server)
#   /server/data    worlds, backups, logs, command inbox             (volume, one per server)
#   /server/steam   SteamCMD and the cached Steam login               (volume, may be shared)

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS dotnet

FROM debian:trixie-slim

ARG BEPINEX_VERSION=5.4.23.6
ARG BEPINEX_SHA256=6c57a714a892efb4e9e1fef63d608a3391f30ec984031c465404e4ee381a0755
ARG STEAMCMD_URL=https://steamcdn-a.akamaihd.net/client/installer/steamcmd_linux.tar.gz

ENV DEBIAN_FRONTEND=noninteractive \
    WINEPREFIX=/home/planetcrafter/.wine \
    WINEDEBUG=-all \
    WINEDLLOVERRIDES="mscoree,mshtml=;winhttp=n,b" \
    DOTNET_ROOT=/opt/dotnet \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1 \
    DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1 \
    DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 \
    TZ=UTC

# Wine (64-bit only: the game is a 64-bit program), a virtual display for Unity, the 32-bit C
# runtime SteamCMD needs, and the server user. The Wine prefix is created here so that every
# container starts from the same prepared prefix; its copies of Wine's own DLLs are hard-linked
# to the installed ones, which keeps them out of the image a second time.
RUN apt-get update \
 && apt-get install -y --no-install-recommends \
        ca-certificates curl unzip procps tini tzdata util-linux \
        xvfb xauth \
        wine wine64 \
        lib32gcc-s1 \
 && rm -rf /var/lib/apt/lists/* \
 && useradd --create-home --uid 1000 --shell /bin/bash planetcrafter \
 && mkdir -p /server/game /server/data /server/steam /tmp/.X11-unix \
 && chmod 1777 /tmp/.X11-unix \
 && chown planetcrafter:planetcrafter /server/game /server/data /server/steam \
 && runuser -u planetcrafter -- env HOME=/home/planetcrafter WINEDLLOVERRIDES="mscoree,mshtml=" \
        sh -c 'wineboot --init; wineserver -w' \
 && hardlink --ignore-owner --ignore-time --quiet /home/planetcrafter/.wine /usr/lib/x86_64-linux-gnu/wine

# .NET SDK, used to build the server plugin against the installed game.
COPY --from=dotnet /usr/share/dotnet /opt/dotnet
RUN ln -s /opt/dotnet/dotnet /usr/local/bin/dotnet && dotnet --version

# BepInEx (verified download) and the SteamCMD bootstrap.
RUN mkdir -p /opt/planetcrafter \
 && curl -fsSL -o /opt/planetcrafter/bepinex.zip \
        "https://github.com/BepInEx/BepInEx/releases/download/v${BEPINEX_VERSION}/BepInEx_win_x64_${BEPINEX_VERSION}.zip" \
 && echo "${BEPINEX_SHA256}  /opt/planetcrafter/bepinex.zip" | sha256sum -c - \
 && echo "${BEPINEX_VERSION}" > /opt/planetcrafter/bepinex.version \
 && curl -fsSL -o /opt/planetcrafter/steamcmd_linux.tar.gz "${STEAMCMD_URL}"

# Plugin sources and the container scripts.
COPY Directory.Build.props PlanetCrafterServer.sln /opt/planetcrafter/source/
COPY build /opt/planetcrafter/source/build
COPY src /opt/planetcrafter/source/src
COPY docker/bin /opt/planetcrafter/bin
COPY docker/lib /opt/planetcrafter/lib
RUN chmod 755 /opt/planetcrafter/bin/* \
 && ln -s /opt/planetcrafter/bin/console /usr/local/bin/console \
 && ln -s /opt/planetcrafter/bin/steam-login /usr/local/bin/steam-login \
 && cd /opt/planetcrafter/source \
 && find . -type f -print0 | sort -z | xargs -0 sha256sum | sha256sum | cut -d' ' -f1 > /opt/planetcrafter/source.sha256

EXPOSE 7777/udp
STOPSIGNAL SIGTERM
ENTRYPOINT ["/usr/bin/tini", "--", "/opt/planetcrafter/bin/entrypoint"]
