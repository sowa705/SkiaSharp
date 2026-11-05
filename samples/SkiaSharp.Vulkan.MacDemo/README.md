# macOS Vulkan demo

A Silk.NET/GLFW window with Skia-drawn buttons, toggle, slider and animation.
Skia Ganesh draws directly into Vulkan swapchain images. Presentation stays on
the GPU; CPU readback occurs only when requesting a PNG screenshot.

## Run on Apple Silicon

Prerequisites: .NET SDK from `global.json`, Xcode, Python 3, Homebrew.

```sh
brew install ninja molten-vk vulkan-loader
./samples/SkiaSharp.Vulkan.MacDemo/run.sh
```

The first run builds the native library from the pinned Skia source. Drag the
slider, pause/resume the animation, toggle the glow, resize the window, or press
Escape to close it. No Apple .NET workloads are required.

The launcher selects Homebrew's Vulkan loader and MoltenVK ICD explicitly. To
use another installed driver:

```sh
VK_DRIVER_FILES=/usr/local/share/vulkan/icd.d/libkosmickrisp_icd.json \
  ./samples/SkiaSharp.Vulkan.MacDemo/run.sh
```

## Verify

```sh
./samples/SkiaSharp.Vulkan.MacDemo/run.sh --self-test --frames 180 \
  --screenshot "$PWD/output/vulkan.png"

# Requires the Khronos validation layer, e.g. from the Vulkan SDK.
./samples/SkiaSharp.Vulkan.MacDemo/run.sh --validate --self-test --frames 180
```

The self-test checks control state, resizes twice, renders the requested number
of frames, and tears down its Vulkan resources. `--validate` fails if the layer
cannot be enabled or reports an error, including during teardown.

On 2026-11-05, Apple M5 Pro / macOS 27.0.1 passed 180 frames and two resizes on
MoltenVK 1.4.2 and the installed Mesa KosmicKrisp build, both with zero validation
errors. MoltenVK emitted a warning that Metal cannot disable primitive restart.
The controls were also inspected in the native window and confirmed working by
the user.

## Presentation bridge

SkiaSharp does not expose Ganesh's `BackendSurfaceAccess::kPresent` flush or GPU
wait/signal semaphores. `Present.cpp` supplies a demo-local export that asks Skia
to transition its image to the presentation layout, then synchronously submits.
`build-native.sh` links this helper into a separate demo copy of libSkiaSharp;
the normal shipping C ABI and native output remain unchanged. The demo does not
guess Skia's current image layout or present a CPU-rendered bitmap.

This intentionally serializes frames. A reusable Vulkan view should expose
presentation flushes and GPU synchronization, then pipeline frames. This sample
uses custom canvas controls; it does not turn existing `SKGLView` controls into
Vulkan views.

See the [code review](../../documentation/dev/macos-vulkan-review.md) and the
[independent NuGet CI](../../documentation/dev/fork-vulkan-packages.md).
