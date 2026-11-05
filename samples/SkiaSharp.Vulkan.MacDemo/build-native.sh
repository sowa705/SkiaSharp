#!/usr/bin/env bash
set -euo pipefail
sample_dir="$(cd "$(dirname "$0")" && pwd)"
repo_dir="$(cd "$sample_dir/../.." && pwd)"
cd "$repo_dir"
if [[ "$(uname -m)" != arm64 ]]; then
  echo 'This demo build script currently targets macOS ARM64.' >&2
  exit 1
fi
git submodule update --init externals/skia
dotnet tool restore
SUPPORT_VULKAN=true DOTNET_ROLL_FORWARD=Major dotnet cake --target=externals-macos --arch=arm64
mkdir -p "$sample_dir/native"
xcrun clang++ -std=c++20 -arch arm64 -mmacosx-version-min=12.0 -DSK_GANESH -DSK_VULKAN \
  -I "$repo_dir/externals/skia" -c "$sample_dir/Present.cpp" -o "$sample_dir/native/Present.o"
# Link the demo-only presentation helper into a separate copy of libSkiaSharp.
# The normal output/native library and the shipping C ABI are unchanged.
xcodebuild archive -project native/macos/libSkiaSharp/libSkiaSharp.xcodeproj \
  -scheme libSkiaSharp -configuration Release -sdk macosx -arch arm64 \
  -derivedDataPath "$sample_dir/native/derived" -archivePath "$sample_dir/native/SkiaSharp.xcarchive" \
  'SKIP_INSTALL=NO' 'BUILD_LIBRARIES_FOR_DISTRIBUTION=YES' \
  "OTHER_LDFLAGS=\$(inherited) \"$sample_dir/native/Present.o\""
cp "$sample_dir/native/SkiaSharp.xcarchive/Products/@rpath/libSkiaSharp.dylib" "$sample_dir/native/libSkiaSharp.dylib"
codesign --force --sign - --timestamp=none "$sample_dir/native/libSkiaSharp.dylib"
