#!/usr/bin/env bash
set -euo pipefail

if [ -x "$HOME/.dotnet/dotnet" ]; then
  export DOTNET_ROOT="$HOME/.dotnet"
  case ":$PATH:" in
    *":$HOME/.dotnet:"*) ;;
    *) export PATH="$HOME/.dotnet:$PATH" ;;
  esac
fi
export AVALONIA_TELEMETRY_OPTOUT=1
export DOTNET_CLI_TELEMETRY_OPTOUT=1

usage() {
  cat <<'EOF'
Usage: tools/check.sh [--fast [filter]]

Runs build, tests, and whitespace formatting check in Release mode.
  --fast [filter]  Incremental build, optional test class filter, and
                   whitespace check on changed .cs files only.
  -h, --help       Show this help text.
EOF
}

fast=0
filter=""
while [ $# -gt 0 ]; do
  case "$1" in
    --fast)
      fast=1
      if [ $# -gt 1 ] && [ "${2#-}" = "$2" ]; then
        filter="$2"
        shift
      fi
      ;;
    -h|--help)
      usage
      exit 0
      ;;
    *)
      echo "error: unknown argument '$1'" >&2
      usage >&2
      exit 2
      ;;
  esac
  shift
done

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"
case "$(uname -s)" in
  MINGW*|MSYS*|CYGWIN*) solution="$root/Neap.sln" ;;
  *) solution="$root/Neap.Linux.slnf" ;;
esac

total_start="$(date +%s)"

run_step() {
  local name="$1"
  shift
  local start out rc
  start="$(date +%s)"
  set +e
  out="$("$@" 2>&1)"
  rc=$?
  set -e
  local elapsed=$(( $(date +%s) - start ))
  if [ "$rc" -ne 0 ]; then
    if [ -n "$out" ]; then
      printf '%s\n' "$out"
    fi
    printf 'FAIL  %s failed after %ds\n' "$name" "$elapsed"
    exit 1
  fi
  printf 'ok    %s %ds\n' "$name" "$elapsed"
}

run_step build dotnet build "$solution" -c Release --nologo -v:q

if [ "$fast" -eq 1 ] && [ -n "$filter" ]; then
  if [[ "$filter" != *'*'* && "$filter" != *'.'* ]]; then
    filter="*${filter}*"
  fi
  run_step tests dotnet test --project "$root/tests/Neap.Core.Tests" -c Release --no-build -- --filter-class "$filter"
else
  run_step tests dotnet test --project "$root/tests/Neap.Core.Tests" -c Release --no-build
fi

if [ "$fast" -eq 1 ]; then
  mapfile -t changed_cs < <(
    {
      git -C "$root" diff --name-only HEAD -- '*.cs' 2>/dev/null || true
      git -C "$root" ls-files --others --exclude-standard -- '*.cs' 2>/dev/null || true
    } | sort -u | while IFS= read -r f; do
      [ -n "$f" ] && [ -f "$root/$f" ] && printf '%s\n' "$f"
    done
  )
  if [ "${#changed_cs[@]}" -eq 0 ]; then
    printf 'ok    format 0s (no changed .cs files)\n'
  else
    format_changed() {
      (cd "$root" && dotnet format whitespace --folder --verify-no-changes --include "${changed_cs[@]}")
    }
    run_step format format_changed
  fi
else
  run_step format dotnet format whitespace "$solution" --verify-no-changes --no-restore
fi

total_elapsed=$(( $(date +%s) - total_start ))
printf 'ok    ready in %ds\n' "$total_elapsed"
