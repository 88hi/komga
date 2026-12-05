# Project Guidelines

## Project Structure
- `Jellyfin.Plugin.Komga`: Jellyfin Komga plugin backend (.NET 10)
- `Jellyfin.Plugin.Komga.Tests`: Backend unit tests (xUnit)
- `next-ui`: Frontend (Vue 3 / Vuetify / Vite, built into `Jellyfin.Plugin.Komga/Web/Assets/ui/`)
- `build-plugin.sh` / `build-plugin.ps1`: Build frontend + backend and package `dist/Jellyfin.Plugin.Komga_1.0.0.0.zip`
- `backup/komga-legacy`: Archived legacy Komga JVM backend, desktop tray, and legacy webui (reference only; do not modify unless asked)
