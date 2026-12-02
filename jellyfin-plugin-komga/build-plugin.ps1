$ErrorActionPreference = "Stop"

$RootDir = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$NextUiDir = Join-Path $RootDir "next-ui"
$PluginDir = Join-Path $RootDir "jellyfin-plugin-komga\Jellyfin.Plugin.Komga"
$UiAssetsDir = Join-Path $PluginDir "Web\Assets\ui"
$OutDir = Join-Path $RootDir "jellyfin-plugin-komga\dist"
$PkgDir = Join-Path $OutDir "Komga"

Write-Host "==> Building next-ui..."
Push-Location $NextUiDir
npm run build:with-i18n
Pop-Location

Write-Host "==> Syncing next-ui dist to plugin embedded assets..."
if (Test-Path $UiAssetsDir) { Remove-Item -Recurse -Force $UiAssetsDir }
New-Item -ItemType Directory -Force -Path $UiAssetsDir | Out-Null
Copy-Item -Recurse -Force (Join-Path $NextUiDir "dist\*") $UiAssetsDir

Write-Host "==> Publishing Jellyfin.Plugin.Komga (Release, net10.0)..."
if (Test-Path $OutDir) { Remove-Item -Recurse -Force $OutDir }
New-Item -ItemType Directory -Force -Path $PkgDir | Out-Null
dotnet publish (Join-Path $PluginDir "Jellyfin.Plugin.Komga.csproj") -c Release -o (Join-Path $OutDir "publish")

$PublishDir = Join-Path $OutDir "publish"
Copy-Item (Join-Path $PublishDir "Jellyfin.Plugin.Komga.dll") $PkgDir
Copy-Item (Join-Path $PublishDir "Microsoft.Data.Sqlite.dll") $PkgDir
Copy-Item (Join-Path $PublishDir "SQLitePCLRaw.*.dll") $PkgDir
Copy-Item (Join-Path $PublishDir "SharpCompress.dll") $PkgDir
Copy-Item (Join-Path $PublishDir "SkiaSharp.dll") $PkgDir
if (Test-Path (Join-Path $PublishDir "ZstdSharp.dll")) {
    Copy-Item (Join-Path $PublishDir "ZstdSharp.dll") $PkgDir
}

foreach ($rid in @("win-x64", "win-arm64", "linux-x64", "linux-arm64")) {
    $srcNative = Join-Path $PublishDir "runtimes\$rid\native"
    if (Test-Path $srcNative) {
        $dstNative = Join-Path $PkgDir "runtimes\$rid\native"
        New-Item -ItemType Directory -Force -Path $dstNative | Out-Null
        Get-ChildItem $srcNative -File | Where-Object { $_.Extension -ne ".pdb" } | Copy-Item -Destination $dstNative
    }
}
$WinNative = Join-Path $PkgDir "runtimes\win-x64\native"
if (Test-Path $WinNative) {
    Copy-Item (Join-Path $WinNative "*.dll") $PkgDir
}

Copy-Item (Join-Path $RootDir "jellyfin-plugin-komga\meta.json") $PkgDir

$ZipPath = Join-Path $OutDir "Jellyfin.Plugin.Komga_1.0.0.0.zip"
Compress-Archive -Path $PkgDir -DestinationPath $ZipPath -Force
Write-Host "==> Done! Package created at: $ZipPath"
