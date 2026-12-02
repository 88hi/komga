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

echo "==> Building Jellyfin.Plugin.Komga (Release, net10.0)..."
rm -rf "$OUT_DIR"
mkdir -p "$PKG_DIR"
dotnet build "$PLUGIN_DIR/Jellyfin.Plugin.Komga.csproj" -c Release -o "$OUT_DIR/publish"

echo "==> Collecting clean plugin payload (reuses Jellyfin 12 runtime libraries)..."
cp "$OUT_DIR/publish/Jellyfin.Plugin.Komga.dll" "$PKG_DIR/"
cp "$ROOT_DIR/jellyfin-plugin-komga/meta.json" "$PKG_DIR/"

pushd "$OUT_DIR" >/dev/null
zip -r "Jellyfin.Plugin.Komga_1.0.0.0.zip" "Komga" >/dev/null
popd >/dev/null

echo "==> Done! Package created at: $OUT_DIR/Jellyfin.Plugin.Komga_1.0.0.0.zip"
