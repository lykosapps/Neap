#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
sdk_version="$(python3 -c 'import json, sys; print(json.load(open(sys.argv[1]))["sdk"]["version"])' "$root/global.json")"

export DOTNET_ROOT="$HOME/.dotnet"
case ":$PATH:" in
  *":$HOME/.dotnet:"*) ;;
  *) export PATH="$HOME/.dotnet:$PATH" ;;
esac
export AVALONIA_TELEMETRY_OPTOUT=1
export DOTNET_CLI_TELEMETRY_OPTOUT=1

has_sdk() {
  dotnet --list-sdks 2>/dev/null | grep -Fq "${sdk_version} "
}

if ! has_sdk; then
  tmp_script="$(mktemp)"
  trap 'rm -f "$tmp_script"' EXIT
  curl -fsSL https://dot.net/v1/dotnet-install.sh -o "$tmp_script"
  bash "$tmp_script" --version "$sdk_version" --install-dir "$HOME/.dotnet" --no-path
  rm -f "$tmp_script"
  trap - EXIT
fi

if ! has_sdk; then
  echo "error: .NET SDK ${sdk_version} was not found after installation." >&2
  dotnet --list-sdks >&2 || true
  exit 1
fi

touch "$HOME/.bashrc"
sed -i '/case \$- in/,/esac/d' "$HOME/.bashrc" 2>/dev/null || true

if ! grep -Fq '# Neap devbox dotnet' "$HOME/.bashrc"; then
  cat >> "$HOME/.bashrc" <<'EOF'

# Neap devbox dotnet
export DOTNET_ROOT="$HOME/.dotnet"
case ":$PATH:" in
  *":$HOME/.dotnet:"*) ;;
  *) export PATH="$HOME/.dotnet:$PATH" ;;
esac
export AVALONIA_TELEMETRY_OPTOUT=1
export DOTNET_CLI_TELEMETRY_OPTOUT=1
EOF
fi

if [ -f "$root/Neap.Linux.slnf" ]; then
  dotnet restore "$root/Neap.Linux.slnf"
fi

if [ -d "$root/.git/hooks" ]; then
  for hook in pre-commit commit-msg pre-push; do
    if [ -f "$root/tools/$hook" ]; then
      if [ ! -f "$root/.git/hooks/$hook" ] || ! cmp -s "$root/tools/$hook" "$root/.git/hooks/$hook"; then
        cp "$root/tools/$hook" "$root/.git/hooks/$hook"
        chmod +x "$root/.git/hooks/$hook"
      fi
    fi
  done
fi
