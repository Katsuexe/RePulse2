#!/usr/bin/env bash
# Usage : ./scripts/release.sh [version]    (défaut : 0.0.1)
# Produit les archives Windows et Linux dans releases/version<version>/<horodatage>/
set -euo pipefail

VERSION="${1:-0.0.1}"
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OUT="$ROOT/releases/version$VERSION/$(date +%Y%m%d-%H%M%S)"
DOTNET="${DOTNET:-dotnet}"

for cmd in "$DOTNET" tar zip; do
  command -v "$cmd" >/dev/null || { echo "Commande introuvable : $cmd" >&2; exit 1; }
done

for rid in win-x64 linux-x64; do
  dir="$OUT/repulse-$rid"
  for p in Web Desktop Cli; do
    echo "== WebOsTv.$p ($rid)"
    "$DOTNET" publish "$ROOT/src/WebOsTv.$p/WebOsTv.$p.csproj" -c Release -r "$rid" \
      --self-contained true -p:PublishSingleFile=true \
      -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableWindowsTargeting=true \
      -o "$dir"
  done

  ext=""
  [[ $rid == win-* ]] && ext=".exe"
  mv "$dir/WebOsTv.Desktop$ext" "$dir/Repulse$ext"
  find "$dir" \( -name '*.pdb' -o -name web.config \) -delete

  if [[ $rid == win-* ]]; then
    (cd "$OUT" && zip -qr "repulse-$rid.zip" "repulse-$rid")
  else
    chmod +x "$dir/Repulse" "$dir/WebOsTv.Web" "$dir/WebOsTv.Cli"
    tar -czf "$OUT/repulse-$rid.tar.gz" -C "$OUT" "repulse-$rid"
  fi
done

echo "Archives créées dans : $OUT"
