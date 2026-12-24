#!/bin/sh
# Fetches what the mods are compiled against into refs/: the BepInEx release the packages pin, and the Hollow Knight
# reference assemblies the modding community publishes for building mods. Silksong's come from NuGet with the project.
set -e
cd "$(dirname "$0")/.." && mkdir -p refs/hk refs/bepinex && cd refs
curl -sSfL https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.5/BepInEx_win_x64_5.4.23.5.zip -o bepinex.zip
echo "82f9878551030f54657792c0740d9d51a09500eeae1fba21106b0c441e6732c4  bepinex.zip" | sha256sum -c
unzip -qoj bepinex.zip 'BepInEx/core/*.dll' -d bepinex
curl -sSfL https://files.hk-modding.org/managed-windows.zip -o hk.zip
unzip -qoj hk.zip '*.dll' -d hk
# The current Hollow Knight build (Unity 6), from the modding API's own release for it.
mkdir -p hk-now
curl -sSfL https://github.com/hk-modding/api/releases/download/1.5.12620-78/moddingapi.v78.windows.zip -o hk-now.zip
unzip -qoj hk-now.zip '*.dll' -d hk-now
