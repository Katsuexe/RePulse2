#!/bin/bash
set -e

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" &> /dev/null && pwd)"
cd "$SCRIPT_DIR"

SRC_DIR="$SCRIPT_DIR"
RELEASE_DIR="$SRC_DIR/../release"

rm -rf "$RELEASE_DIR"
mkdir -p "$RELEASE_DIR/win-x64"
mkdir -p "$RELEASE_DIR/linux-x64"

# 1. Build WebOsTv.Web
echo "Publishing Web Server for win-x64..."
dotnet publish WebOsTv.Web/WebOsTv.Web.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o "$RELEASE_DIR/win-x64"
echo "Publishing Web Server for linux-x64..."
dotnet publish WebOsTv.Web/WebOsTv.Web.csproj -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -o "$RELEASE_DIR/linux-x64"

# 2. Build WebOsTv.Desktop
echo "Publishing Desktop Launcher for win-x64..."
dotnet publish WebOsTv.Desktop/WebOsTv.Desktop.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o "$RELEASE_DIR/win-x64"

echo "Publishing Desktop Launcher for linux-x64..."
dotnet publish WebOsTv.Desktop/WebOsTv.Desktop.csproj -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o "$RELEASE_DIR/linux-x64"

# 3. Nettoyage des fichiers inutiles (debug symbols, IIS config)
echo "Stripping debug files..."
find "$RELEASE_DIR" -name "*.pdb" -delete
find "$RELEASE_DIR" -name "web.config" -delete

# 4. Renommage des exécutables principaux
echo "Renaming executables..."
mv "$RELEASE_DIR/win-x64/WebOsTv.Desktop.exe" "$RELEASE_DIR/win-x64/Repulse.exe"
mv "$RELEASE_DIR/linux-x64/WebOsTv.Desktop"    "$RELEASE_DIR/linux-x64/Repulse"

# 5. Create zip archives
cd "$RELEASE_DIR"
zip -r RePulse_win-x64.zip win-x64/
tar -czvf RePulse_linux-x64.tar.gz linux-x64/

echo "Done! The standalone executables are in $RELEASE_DIR/win-x64 and $RELEASE_DIR/linux-x64."
