#!/usr/bin/env bash
set -euo pipefail

source_game="${1:?Usage: bash tests/injectors-task/run.sh <built game directory>}"
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
temp="$(mktemp -d)"
trap 'rm -rf "$temp"' EXIT
game="$temp/game with spaces"

mkdir -p "$game/BattleTech_Data/Managed" "$game/Mods/ModTek/lib" "$game/Mods/ModTek/Injectors"
cp -R "$source_game/BattleTech_Data/Managed/." "$game/BattleTech_Data/Managed/"
cp -R "$source_game/Mods/ModTek/lib/." "$game/Mods/ModTek/lib/"
cp "$source_game/Mods/ModTek/Injectors/ModTekInjector.dll" "$game/Mods/ModTek/Injectors/"

dotnet msbuild "$root/tests/injectors-task/Integration.proj" -t:Test "-p:GameDir=$game" -nodeReuse:false
if cmp -s "$game/BattleTech_Data/Managed/Assembly-CSharp.dll" "$game/Mods/.modtek/AssembliesInjected/Assembly-CSharp.dll"; then
  printf '%s\n' 'ModTekInjector did not modify Assembly-CSharp.dll' >&2
  exit 1
fi
printf '%s\n' 'Injector task integration test passed'
