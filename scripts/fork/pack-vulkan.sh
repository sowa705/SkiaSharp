#!/usr/bin/env bash
set -euo pipefail
repo_dir="$(cd "$(dirname "$0")/../.." && pwd)"
cd "$repo_dir"
suffix="${1:-vulkan.local}"
package_dir="$repo_dir/output/nugets-vulkan-fork"
# Check every native input before creating packages; never publish partial RIDs.
python3 scripts/fork/verify-vulkan-packages.py --native-only
mkdir -p "$package_dir"
shopt -s nullglob
for package in "$package_dir"/Sowa705.SkiaSharp*.nupkg; do rm -- "$package"; done
for project in \
  binding/SkiaSharp.NativeAssets.macOS/SkiaSharp.NativeAssets.macOS.csproj \
  binding/SkiaSharp.NativeAssets.Win32/SkiaSharp.NativeAssets.Win32.csproj \
  binding/SkiaSharp.NativeAssets.Linux/SkiaSharp.NativeAssets.Linux.csproj \
  binding/SkiaSharp/SkiaSharp.csproj \
  source/SkiaSharp.Vulkan/SkiaSharp.Vulkan.Silk.NET/SkiaSharp.Vulkan.Silk.NET.csproj; do
  dotnet pack "$project" -c Release \
    -p:SkiaSharpForkPackages=true -p:VersionSuffix="$suffix" \
    -p:AssemblyVersionGitSha="$(git rev-parse HEAD)" \
    -p:AssemblyVersionGitBranch="$(git branch --show-current)" \
    -o "$package_dir"
done
python3 scripts/fork/verify-vulkan-packages.py "$suffix"
