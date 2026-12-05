#!/usr/bin/env bash

set -euo pipefail

cd "$(dirname "$0")"

if [[ ${DRY_RUN:-true} == false ]]
then
  dotnet format whitespace . --folder --exclude HarmonyXInterop
else
  dotnet format whitespace . --folder --exclude HarmonyXInterop --verify-no-changes
fi
