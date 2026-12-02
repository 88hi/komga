#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
NEXT_UI_DIR="$ROOT_DIR/next-ui"
PLUGIN_DIR="$ROOT_DIR/jellyfin-plugin-komga/Jellyfin.Plugin.Komga"
UI_ASSETS_DIR="$PLUGIN_DIR/Web/Assets/ui"
OUT_DIR="$ROOT_DIR/jellyfin-plugin-komga/dist"
PKG_DIR="$OUT_DIR/Komga"

echo "==> Building next-ui..."
pushd "$NEXT_UI_DIR" >/dev/null
npm run build:with-i18n
popd >/dev/null

echo "==> Syncing next-ui dist to plugin embedded assets..."
rm -rf "$UI_ASSETS_DIR"
mkdir -p "$UI_ASSETS_DIR"
cp -R "$NEXT_UI_DIR/dist/." "$UI_ASSETS_DIR/"

echo "==> Publishing Jellyfin.Plugin.Komga (Release, net10.0)..."
rm -rf "$OUT_DIR"
mkdir -p "$PKG_DIR"
dotnet publish "$PLUGIN_DIR/Jellyfin.Plugin.Komga.csproj" -c Release -o "$OUT_DIR/publish"

echo "==> Collecting plugin payload for Windows Jellyfin 12..."
cp "$OUT_DIR/publish/Jellyfin.Plugin.Komga.dll" "$PKG_DIR/"
cp "$OUT_DIR/publish/Jellyfin.Plugin.Komga.pdb" "$PKG_DIR/" 2>/dev/null || true
cp "$OUT_DIR/publish/Microsoft.Data.Sqlite.dll" "$PKG_DIR/"
cp "$OUT_DIR/publish/SQLitePCLRaw."*.dll "$PKG_DIR/"
cp "$OUT_DIR/publish/SharpCompress.dll" "$PKG_DIR/"
cp "$OUT_DIR/publish/SkiaSharp.dll" "$PKG_DIR/"
cp "$OUT_DIR/publish/ZstdSharp.dll" "$PKG_DIR/" 2>/dev/null || true

# Copy native runtimes for Windows (x64/arm64) and standard Linux (x64/arm64), excluding huge PDBs
if [ -d "$OUT_DIR/publish/runtimes" ]; then
  for rid in win-x64 win-arm64 linux-x64 linux-arm64; do
    if [ -d "$OUT_DIR/publish/runtimes/$rid/native" ]; then
      mkdir -p "$PKG_DIR/runtimes/$rid/native"
      find "$OUT_DIR/publish/runtimes/$rid/native" -type f ! -name "*.pdb" -exec cp {} "$PKG_DIR/runtimes/$rid/native/" \;
    fi
  done
  # Place Windows x64 native DLLs next to plugin DLL for Jellyfin AssemblyLoadContext resolution
  if [ -d "$PKG_DIR/runtimes/win-x64/native" ]; then
    cp -f "$PKG_DIR/runtimes/win-x64/native/"*.dll "$PKG_DIR/" 2>/dev/null || true
  fi
fi

cp "$ROOT_DIR/jellyfin-plugin-komga/meta.json" "$PKG_DIR/"

pushd "$OUT_DIR" >/dev/null
zip -r "Jellyfin.Plugin.Komga_1.0.0.0.zip" "Komga" >/dev/null
popd >/dev/null

echo "==> Done! Package created at: $OUT_DIR/Jellyfin.Plugin.Komga_1.0.0.0.zip"
