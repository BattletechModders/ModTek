#!/usr/bin/env bash
# BattleHinge cross-platform POSIX launcher (Linux x64 + macOS Universal2)
# Clean-room LGPL-2.1 script compatible with macOS bash 3.2 and Linux bash 4+.
set -eu

BH_EXEC_NAME="${BH_EXECUTABLE_NAME:-BattleTech}"

# Resolve the directory containing this script cleanly without relying on readlink -f.
script_dir_part="${0%/*}"
if [ "$script_dir_part" = "$0" ]; then
  script_dir_part="."
fi
BASEDIR="$(cd "$script_dir_part" && pwd -P)"

if [ "${BH_TRACE:-0}" = "1" ]; then
  set -x
fi

# When invoked as a Steam wrapper ("./run.sh %command% [args...]"), Steam or a pre-launcher
# may pass shim commands ahead of BattleTech. Inject ourselves immediately before the binary.
exec_path=""
forward_args=()
inserted=0
idx=0

for arg in "$@"; do
  if [ "$inserted" -eq 0 ] && [ -x "$arg" ] && [ "$(basename "$arg")" = "$BH_EXEC_NAME" ]; then
    if [ "$idx" -eq 0 ]; then
      exec_path="$arg"
    else
      inserted=1
      forward_args+=("${BASEDIR}/run.sh" "$arg")
    fi
  else
    forward_args+=("$arg")
  fi
  idx=$((idx + 1))
done

if [ "$inserted" -eq 1 ]; then
  exec "${forward_args[@]}"
fi

if [ "${#forward_args[@]}" -gt 0 ]; then
  set -- "${forward_args[@]}"
else
  set --
fi

# Drop the first arg if we already captured it into exec_path so remaining game args stay intact.
if [ -n "$exec_path" ] && [ "$#" -gt 0 ]; then
  shift
fi

os_name="$(uname -s)"
case "${os_name}" in
  Linux*)
    if [ -z "$exec_path" ]; then
      exec_path="${BASEDIR}/${BH_EXEC_NAME}"
      cd "${BASEDIR}"
    fi
    set -- "$exec_path" "$@"

    # Prevent Mono System.ConsoleDriver terminfo errors on newer Linux distros.
    export TERM="xterm"
    export LD_LIBRARY_PATH="${BASEDIR}${LD_LIBRARY_PATH:+:${LD_LIBRARY_PATH}}"
    # Steam's overlay renderer hangs inside its own dlopen workaround before Unity starts on some systems.
    # Remove it from inherited preloads while keeping every other preload and BattleHinge itself.
    filtered_preload=""
    if [ -n "${LD_PRELOAD:-}" ]; then
      old_ifs="$IFS"
      IFS=":"
      for entry in $LD_PRELOAD; do
        case "${entry##*/}" in
          gameoverlayrenderer.so) ;;
          *) filtered_preload="${filtered_preload:+${filtered_preload}:}${entry}" ;;
        esac
      done
      IFS="$old_ifs"
    fi
    export LD_PRELOAD="libbattlehinge.so${filtered_preload:+:${filtered_preload}}"

    if [ "${MODTEK_DISABLE_ASLR:-}" = "true" ]; then
      set -- "setarch" "-R" "$@"
    fi
  ;;
  Darwin*)
    contents_dir="$(dirname "$BASEDIR")"
    if [ -z "$exec_path" ]; then
      exec_path="${contents_dir}/MacOS/${BH_EXEC_NAME}"
    fi
    set -- "$exec_path" "$@"

    if [ -d "${BASEDIR}/Data" ] && { [ ! -e "${BASEDIR}/BattleTech_Data" ] || [ -L "${BASEDIR}/BattleTech_Data" ]; }; then
      ln -fs Data "${BASEDIR}/BattleTech_Data"
    fi

    inherited_libraries="${DYLD_INSERT_LIBRARIES:-${STEAM_DYLD_INSERT_LIBRARIES:-}}"
    export DYLD_INSERT_LIBRARIES="${BASEDIR}/libbattlehinge.dylib${inherited_libraries:+:${inherited_libraries}}"
    if [ "$(uname -m)" = "arm64" ]; then
      case " $(lipo -archs "$exec_path" 2>/dev/null || true) " in
        *" arm64 "*) ;;
        *)
          # arch is a SIP-protected platform binary, so pass DYLD_INSERT_LIBRARIES explicitly for Rosetta.
          set -- arch -x86_64 -e DYLD_INSERT_LIBRARIES="${DYLD_INSERT_LIBRARIES}" "$@"
        ;;
      esac
    fi
  ;;
  *)
    echo "Unsupported operating system (${os_name})" >&2
    exit 1
  ;;
esac

exec "$@"
