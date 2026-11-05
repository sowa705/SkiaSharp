#!/usr/bin/env bash
set -euo pipefail
sample_dir="$(cd "$(dirname "$0")" && pwd)"
if [[ ! -f "$sample_dir/native/libSkiaSharp.dylib" ]]; then
  "$sample_dir/build-native.sh"
fi
# Use the same Vulkan loader for GLFW, Silk.NET, and Skia callbacks. Select one ICD
# explicitly because this laptop has multiple MoltenVK versions and KosmicKrisp.
brew_prefix="$(brew --prefix)"
export DYLD_LIBRARY_PATH="$brew_prefix/opt/vulkan-loader/lib${DYLD_LIBRARY_PATH:+:$DYLD_LIBRARY_PATH}"
export VK_DRIVER_FILES="${VK_DRIVER_FILES:-$brew_prefix/etc/vulkan/icd.d/MoltenVK_icd.json}"
export VK_ICD_FILENAMES="$VK_DRIVER_FILES"
dotnet build "$sample_dir/SkiaSharp.Vulkan.MacDemo.csproj" -p:TargetFrameworks=net10.0 --nologo
exec dotnet "$sample_dir/bin/Debug/net10.0/SkiaSharp.Vulkan.MacDemo.dll" "$@"
