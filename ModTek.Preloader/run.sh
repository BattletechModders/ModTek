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
    export LD_PRELOAD="libbattlehinge.so${LD_PRELOAD:+:${LD_PRELOAD}}"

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
    bh_insert_libraries="${BASEDIR}/libbattlehinge.dylib${inherited_libraries:+:${inherited_libraries}}"
    if [ "$(uname -m)" = "arm64" ]; then
      archs=" $(lipo -archs "$exec_path" 2>/dev/null || true) "
      case "$archs" in
        *" arm64 "*)
          set -- env DYLD_INSERT_LIBRARIES="${bh_insert_libraries}" "$@"
        ;;
        *)
          set -- arch -x86_64 -e DYLD_INSERT_LIBRARIES="${bh_insert_libraries}" "$@"
        ;;
      esac
    else
      set -- env DYLD_INSERT_LIBRARIES="${bh_insert_libraries}" "$@"
    fi
  ;;
  *)
    echo "Unsupported operating system (${os_name})" >&2
    exit 1
  ;;
esac

exec "$@"
