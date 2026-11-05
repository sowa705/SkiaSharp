# macOS Vulkan review — 2026-11-05

The fork was rebased from `f57ead2f` onto upstream main
`e4d3db68e897ef1d83b72eaee81f6e9a1bb195de`. Its single non-merge change,
`feature/enable-vk-on-macos`, applied cleanly. Skia is the upstream-pinned
`ce0fc683a40c6ba84d55072f31aa48d55c8f2131` (M157); no submodule changes were needed.

## Findings

1. **Enabling the native backend works.** The fork's `SUPPORT_VULKAN` switch in
   `native/macos/build.cake` emits `skia_use_vulkan=true`, alongside Metal and
   Graphite. M157's GN core target propagates `SK_VULKAN` to the C shims, and
   `src/c/gr_context.cpp` creates the default Vulkan allocator required by recent
   Skia. An ARM64 source build successfully created a Ganesh Vulkan context on
   both tested drivers. Loading MoltenVK alone cannot enable Vulkan in a native
   SkiaSharp build that compiled it out.
2. **There is no ready-made macOS Vulkan window control.** The macOS view code
   supplies CPU/OpenGL views and Apple Metal views. The current upstream also
   has a Silk.NET adapter and headless Vulkan tests, improving on the old fork's
   SharpVk/Win32 tests. Neither provides a macOS swapchain host. The new sample
   uses Silk.NET Windowing/Input/Vulkan 2.23.0 and GLFW's surface creation.
3. **Presentation is missing from the managed API.** `GRContext.Flush(surface)`
   does not expose `SkSurfaces::BackendSurfaceAccess::kPresent` or signal/wait
   semaphores. The sample's native bridge lets Skia transition the actual image
   and waits for completion before presenting on the same queue. It avoids
   assuming a color-attachment layout after arbitrary Skia operations. A
   production view needs an additive managed/native presentation and semaphore
   API; this demo helper is not part of the NuGet C ABI.
4. **Portability setup belongs to the host.** MoltenVK enumeration needs the
   portability instance extension/flag and the portability-subset device
   extension when advertised. Pass the enabled extensions and enabled feature
   values to Skia, and use function pointers from the same loader/device.
   The sample also requests transfer-source and transfer-destination swapchain
   usage, which Ganesh requires even for wrapped render targets.
5. **Existing test policy does not validate macOS Vulkan.**
   `tests/Tests/SkiaSharp/Gpu/GpuPolicy.cs` excludes macOS from Ganesh/Graphite
   Vulkan. `SilkVkContext` also lacks MoltenVK portability setup. The unchanged
   solution passed 6,586 tests with 48 existing skips; this does not establish
   macOS Vulkan coverage. The sample's explicit driver runs supply that proof.
   The new package CI separately verifies packaged native deployment and Vulkan
   entry points on all five target runtimes, without assuming hosted GPU access.

## Driver options

| Option | Result / use |
| --- | --- |
| MoltenVK through the Vulkan loader | Tested on M5 Pro. 180 frames, two resizes, control-state checks, zero validation errors. One primitive-restart warning. Default sample route. Supports a broader range of Apple devices/OS versions. |
| Mesa KosmicKrisp through the loader | Tested using the laptop's installed Mesa 26.2 development driver. Same checks passed, zero validation errors/warnings observed. A useful alternative for modern Apple Silicon; Mesa documents Metal 4 and macOS 26+ requirements. |
| Direct MoltenVK loading | Silk.NET can fall back to it, but GLFW and Skia must resolve the same implementation. The loader plus a selected ICD makes alternative-driver testing and validation layers straightforward. |
| SwiftShader | Software Vulkan is useful for diagnostics; it does not meet the hardware-rendering objective. Not tested here. |
| Skia's native Metal backend | Existing Apple view integration avoids Vulkan translation and is suitable when Vulkan portability is unnecessary. It does not meet this demo's Vulkan objective. |

The laptop had two MoltenVK installations plus KosmicKrisp. Unrestricted loader
enumeration produced duplicate Objective-C class warnings. The sample selects
one ICD per process rather than changing global driver installation.

No performance comparison was performed. The demo deliberately uses CPU waits,
so its frame rate should not be treated as a driver benchmark.

## Sources

- [MoltenVK runtime guide](https://github.com/KhronosGroup/MoltenVK/blob/main/Docs/MoltenVK_Runtime_UserGuide.md)
- [Vulkan portability enumeration](https://docs.vulkan.org/refpages/latest/refpages/source/VK_KHR_portability_enumeration.html)
- [Mesa KosmicKrisp](https://docs.mesa3d.org/drivers/kosmickrisp.html)
- [Silk.NET MoltenVK/GLFW issue](https://github.com/dotnet/Silk.NET/issues/2440)

The runtime results above are observations from this laptop, not claims derived
from those documents.
