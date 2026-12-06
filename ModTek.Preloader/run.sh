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

read_ini_key() {
  awk -F= -v sec="$1" -v key="$2" '
    BEGIN { cur="" }
    { gsub(/\r$/, "") }
    /^[ \t]*[#;]/ || /^[ \t]*$/ { next }
    /^[ \t]*\[/ {
      s=$0; sub(/^[ \t]*\[/, "", s); sub(/\].*$/, "", s);
      gsub(/^[ \t]+|[ \t]+$/, "", s); cur=tolower(s); next
    }
    tolower(cur) == tolower(sec) {
      k=$1; gsub(/^[ \t]+|[ \t]+$/, "", k);
      if (tolower(k) == tolower(key)) {
        v=substr($0, index($0, "=") + 1);
        gsub(/^[ \t]+|[ \t]+$/, "", v);
        print v; exit
      }
    }
  ' "${BASEDIR}/doorstop_config.ini" 2>/dev/null || true
}

to_bool_01() {
  case "$(printf '%s' "$1" | tr '[:upper:]' '[:lower:]')" in
    true|1|yes) printf '1' ;;
    false|0|no) printf '0' ;;
    *) printf '%s' "$1" ;;
  esac
}

to_posix_slashes() {
  printf '%s' "$1" | tr '\\' '/' | tr ';' ':'
}

if [ -f "${BASEDIR}/doorstop_config.ini" ]; then
  v="$(read_ini_key General enabled)"; if [ -n "$v" ]; then export DOORSTOP_ENABLED="$(to_bool_01 "$v")"; fi
  v="$(read_ini_key General target_assembly)"; if [ -n "$v" ]; then export DOORSTOP_TARGET_ASSEMBLY="$(to_posix_slashes "$v")"; fi
  v="$(read_ini_key UnityMono dll_search_path_override)"; if [ -n "$v" ]; then export DOORSTOP_MONO_DLL_SEARCH_PATH_OVERRIDE="$(to_posix_slashes "$v")"; fi
  v="$(read_ini_key UnityMono dll_search_path_fallback)"; if [ -n "$v" ]; then export BH_MONO_DLL_SEARCH_PATH_FALLBACK="$(to_posix_slashes "$v")"; fi
  v="$(read_ini_key UnityMono debug_enabled)"; if [ -n "$v" ]; then export DOORSTOP_MONO_DEBUG_ENABLED="$(to_bool_01 "$v")"; fi
  v="$(read_ini_key UnityMono debug_address)"; if [ -n "$v" ]; then export DOORSTOP_MONO_DEBUG_ADDRESS="$v"; fi
  v="$(read_ini_key UnityMono debug_suspend)"; if [ -n "$v" ]; then export DOORSTOP_MONO_DEBUG_SUSPEND="$(to_bool_01 "$v")"; fi
  v="$(read_ini_key CoreCLR platform_lib_dir)"; if [ -n "$v" ]; then export BH_CORECLR_PLATFORM_DIR="$(to_posix_slashes "$v")"; fi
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
    export LD_PRELOAD="${BASEDIR}/libbattlehinge.so${LD_PRELOAD:+:${LD_PRELOAD}}"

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

    bh_insert_libraries="${BASEDIR}/libbattlehinge.dylib${DYLD_INSERT_LIBRARIES:+:${DYLD_INSERT_LIBRARIES}}"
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
